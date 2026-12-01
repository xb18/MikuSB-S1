using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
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
/// 清除所有「强化过等级」的后勤卡（2026-11-29 新增第 618 节，2026-11-30 第 624 节改判据）。
///
/// 用途：刷后勤刷出几百张重复卡后，背包/后勤页翻不动，一键把强化过的卡清掉、只留没养过的。
/// 判据只有一条：**Level > 1 就删**，不再区分满级 / 稀有度。三条保护：
///   1) **没强化过**不删 —— Level <= 1 的留着。新发放的后勤卡最低就是 1 级
///      （AddSupportCardItem 里 Clamp 到 1 ~ MaxLevel），所以 1 级 = 白卡、2 级起才算强化过；
///   2) **已装备**不删 —— 任何角色（含第 2 / 3 队，槽位 7~9 / 10~12）的
///      SupportSlots 里引用了这张卡就跳过，否则角色身上会挂一张不存在的卡；
///   3) **已锁定**不删 —— Flag 带 FLAG_LOCK(2)，锁定本来就是玩家手动标"别动我"。
///
/// 兼容：不加参数直接删；加 dry 只统计不删（先看能清多少张）；数量口径见回执。
/// 背包刷新走 1004 + NtfSyncPlayer（每张卡发 Count=0），与 SupporterCard_Upgrade
/// 吃完材料卡时的下推方式一致。
/// </summary>
[CommandInfo("logiclean", "Delete all upgraded support cards (level above 1; equipped / locked are kept).", "Usage: /logiclean [dry]  (append @uid)", new string[]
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
		int keptRaw = 0;
		int removed = 0;
		NtfSyncPlayer sync = new NtfSyncPlayer();
		StringBuilder msg = new StringBuilder();

		foreach (GameSupportCardInfo card in inv.SupportCards.Values.ToList())
		{
			// 只留没强化过的：1 级（新发出来的白卡）保留，2 级起就算强化过、一律清掉，
			// 不再区分满没满级、什么稀有度。
			if (card.Level <= 1u)
			{
				keptRaw++;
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

		msg.Append($"共 {total} 张，");
		msg.Append(dry ? $"**预演**可删 {removed} 张" : $"已删 {removed} 张");
		msg.Append($"；保留：未强化 {keptRaw} / 装备 {keptEquipped} / 锁定 {keptLocked}");
		msg.Append($"（剩余 {(dry ? total : inv.SupportCards.Count)} 张，uid {player.Uid}）");
		if (dry)
		{
			msg.Append("。确认无误后去掉 dry 再执行一次。");
		}
		Log.Info($"[LogiClean] uid={player.Uid} dry={dry} total={total} removed={removed} " +
			$"raw={keptRaw} equipped={keptEquipped} locked={keptLocked}");
		await arg.SendMsg("logiclean: " + msg);
	}
}
