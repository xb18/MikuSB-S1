using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MikuSB.Data;
using MikuSB.Data.Excel;
using MikuSB.Database;
using MikuSB.Database.Character;
using MikuSB.Database.Inventory;
using MikuSB.Enums.Item;
using MikuSB.Enums.Player;
using MikuSB.GameServer.Game.Player;
using MikuSB.GameServer.Game.Support;
using MikuSB.GameServer.Server;
using MikuSB.GameServer.Server.CallGS;
using MikuSB.Proto;
using MikuSB.Util;

namespace MikuSB.GameServer.Command.Commands;

/// <summary>
/// 清除所有满级后勤卡（2026-11-29 新增，修复记录第 618 节）。
///
/// 用途：刷后勤刷出几百张重复卡后，背包/后勤页翻不动，一键把「已经升满、留着也没用」
/// 的那批清掉，腾出位置。三条硬保护：
///   1) **已装备**的不删 —— 任何角色（含第 2 / 3 队，槽位 7~9 / 10~12）的
///      SupportSlots 里引用了这张卡就跳过，否则角色身上会挂一张不存在的卡；
///   2) **已锁定**的不删 —— Flag 带 FLAG_LOCK(2)，锁定本来就是玩家手动标"别动我"；
///   3) **没满级**的不删 —— Level &lt; SupportCardExcel.MaxLevel 的当作狗粮留着。
///
/// 兼容：不加参数直接删；加 dry 只统计不删（先看能清多少张）；数量口径见回执。
/// 背包刷新走 1004 + NtfSyncPlayer（每张卡发 Count=0），与 SupporterCard_Upgrade
/// 吃完材料卡时的下推方式一致。
/// </summary>
[CommandInfo("logiclean", "Delete all max-level support cards (equipped / locked are kept).", "Usage: /logiclean [dry]  (append @uid)", new string[]
{
	"cleanlogi",
	"logimaxclean",
	"supportclean"
}, new PermEnum[]
{
	PermEnum.Admin,
	PermEnum.Support
})]
public class CommandLogiClean : ICommands
{
	private static readonly Logger Log = new Logger("LogiClean");

	/// <summary>
	/// 后勤卡满级上限兜底值：现版本后勤满级 16 级（1 级上限 10，六次突破抬到 16）。
	/// 这里当**下限**用 —— 配置里给出的 MaxLevel 比它小就不采信，否则一旦配置只写
	/// 了初始上限 10，13 级卡会被误判成满级一起删掉。
	/// </summary>
	private const uint DefaultMaxLevel = 16u;

	[CommandDefault]
	public async ValueTask Run(CommandArg arg)
	{
		if (!(await arg.CheckOnlineTarget()))
		{
			return;
		}
		bool dry = arg.Args.Count > 0 && string.Equals(arg.Args[0], "dry", StringComparison.OrdinalIgnoreCase);
		PlayerInstance player = arg.Target.Player;
		InventoryData inv = player.InventoryManager.InventoryData;
		if (inv.SupportCards == null || inv.SupportCards.Count == 0)
		{
			await arg.SendMsg($"logiclean: 后勤卡一张都没有（uid {player.Uid}）。");
			return;
		}

		// 已装备集合：所有角色（含多队）SupportSlots 里引用的后勤卡 Uid。
		HashSet<uint> equipped = new HashSet<uint>();
		foreach (CharacterInfo girl in player.CharacterManager.CharacterData.Characters)
		{
			if (girl.SupportSlots == null)
			{
				continue;
			}
			foreach (KeyValuePair<uint, uint> slot in girl.SupportSlots)
			{
				if (slot.Value != 0)
				{
					equipped.Add(slot.Value);
				}
			}
		}

		int total = inv.SupportCards.Count;
		int keptEquipped = 0;
		int keptLocked = 0;
		int keptNotMax = 0;
		int removed = 0;
		uint maxSeen = 0u;
		NtfSyncPlayer sync = new NtfSyncPlayer();
		StringBuilder levels = new StringBuilder();

		foreach (GameSupportCardInfo card in inv.SupportCards.Values.ToList())
		{
			uint maxLevel = FindMaxLevel(card.TemplateId);
			if (maxLevel > maxSeen)
			{
				maxSeen = maxLevel;
			}
			if (card.Level < maxLevel)
			{
				keptNotMax++;
				continue;
			}
			if ((card.Flag & ItemFlagEnum.FLAG_LOCK) != 0)
			{
				keptLocked++;
				continue;
			}
			if (equipped.Contains(card.UniqueId))
			{
				keptEquipped++;
				continue;
			}
			removed++;
			if (dry)
			{
				continue;
			}
			Item proto = card.ToProto();
			proto.Count = 0u;
			sync.Items.Add(proto);
			inv.SupportCards.Remove(card.UniqueId);
		}

		if (!dry && removed > 0)
		{
			DatabaseHelper.SaveDatabaseType(inv);
			// 后勤图鉴按「现有卡的最高等级」统计，清卡后必须重算一次，
			// 否则界面还挂在旧数量上（第 618 节起这一项只增不减，见 SupportRikiService）。
			SupportRikiService.Sync(player, sync);
			await player.SendPacket(1004, sync);
			await CallGSRouter.SendScript(arg.Target, "", "{}", sync);
		}

		levels.Append($"满级上限 {maxSeen}，共 {total} 张，");
		levels.Append(dry ? $"**预演**可删 {removed} 张" : $"已删 {removed} 张");
		levels.Append($"；保留：装备 {keptEquipped} / 锁定 {keptLocked} / 未满级 {keptNotMax}");
		levels.Append($"（剩余 {(dry ? total : inv.SupportCards.Count)} 张，uid {player.Uid}）");
		if (dry)
		{
			levels.Append("。确认无误后去掉 dry 再执行一次。");
		}
		Log.Info($"[LogiClean] uid={player.Uid} dry={dry} total={total} removed={removed} " +
			$"equipped={keptEquipped} locked={keptLocked} notMax={keptNotMax} max={maxSeen}");
		await arg.SendMsg("logiclean: " + levels);
	}

	private static uint FindMaxLevel(ulong templateId)
	{
		SupportCardExcel excel = GameData.SupportCardData.FirstOrDefault((SupportCardExcel x) => x.TemplateId == templateId);
		uint maxLevel = excel?.MaxLevel ?? 0u;
		return (maxLevel < DefaultMaxLevel) ? DefaultMaxLevel : maxLevel;
	}
}
