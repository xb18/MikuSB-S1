using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using MikuSB.Database;
using MikuSB.Enums.Player;
using MikuSB.GameServer.Game.Player;
using MikuSB.GameServer.Server;
using MikuSB.GameServer.Server.CallGS;
using MikuSB.GameServer.Server.CallGS.Handlers.Shop;
using MikuSB.Proto;

namespace MikuSB.GameServer.Command.Commands;

/// <summary>
/// 巴德尔试剂（中 / 大）各一批，默认各 100 瓶（2026-11-28 新增，修复记录第 602 节）。
///
/// 物品口径取自 Resources/item/templates/others.json，名称取自
/// Resources/all_language/ui/supplies.json 的 Key：
///   巴德尔试剂(小)  supplies.vigor_box1  [4, 2, 1, 2]  Param1=15 体力   Close=1
///   巴德尔试剂(中)  supplies.vigor_box2  [4, 2, 1, 3]  Param1=30 体力
///   巴德尔试剂(大)  supplies.vigor_box3  [4, 2, 1, 4]  Param1=60 体力
/// 三档同一条 Genre/Detail/Particular 上只靠 Level 区分，Level 5~13 是限时/过期变体
/// （GMnum=0、带 Expiration），不要按 Level 顺序去猜，必须认 I18n 与 GMnum。
/// </summary>
[CommandInfo("vigorbox", "Give Baldr Inhibitor (medium / large) to target.", "Usage: /vigorbox [count=100]  (append @uid)", new string[]
{
	"baldr",
	"vigorbox100",
	"baldrbox"
}, new PermEnum[]
{
	PermEnum.Admin,
	PermEnum.Support
})]
public class CommandVigorBox : ICommands
{
	private static readonly uint[][] Items = new uint[2][]
	{
		new uint[4] { 4u, 2u, 1u, 3u },
		new uint[4] { 4u, 2u, 1u, 4u }
	};

	[CommandDefault]
	public async ValueTask Run(CommandArg arg)
	{
		if (!(await arg.CheckOnlineTarget()))
		{
			return;
		}
		int count = arg.GetInt(0);
		if (count <= 0)
		{
			count = 100;
		}
		if (count > 999999)
		{
			count = 999999;
		}
		PlayerInstance player = arg.Target.Player;
		NtfSyncPlayer sync = new NtfSyncPlayer();
		StringBuilder sb = new StringBuilder();
		int ok = 0;
		foreach (uint[] item in Items)
		{
			// 不能走 IBLogic_BuyGoods.GrantRewardAsync：试剂 LuaType=vigor_box，
			// 奖励接口会把它按体力折算（AddCurrency(4, Param1 × count)）直接加满体力，
			// 背包里一条都不出现。必须用直通入包（第 602 节踩坑记录）。
			var granted = await player.InventoryManager.AddOtherItemRaw(item[0], item[1], item[2], item[3], (uint)count);
			if (granted == null)
			{
				if (sb.Length > 0)
				{
					sb.Append('；');
				}
				sb.Append('L').Append(item[3]).Append("=FAIL");
				continue;
			}
			sync.Items.Add(granted.ToProto());
			ok++;
			if (sb.Length > 0)
			{
				sb.Append('；');
			}
			sb.Append('L').Append(item[3]).Append('=').Append(granted.ItemCount);
		}
		await player.SendPacket(1004, sync);
		await CallGSRouter.SendScript(arg.Target, "", "{}", sync);
		DatabaseHelper.SaveDatabaseType(player.Data);
		DatabaseHelper.SaveDatabaseType(player.InventoryManager.InventoryData);
		await arg.SendMsg($"vigorbox: {ok}/2 成功，各 {count} 瓶。明细 {sb}（背包现有数量，uid {player.Uid}）");
	}
}
