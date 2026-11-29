using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MikuSB.Database;
using MikuSB.Database.Player;
using MikuSB.Enums.Player;
using MikuSB.GameServer.Game.Player;
using MikuSB.GameServer.Server;
using MikuSB.GameServer.Server.CallGS;
using MikuSB.GameServer.Server.CallGS.Handlers.House;
using MikuSB.Proto;

namespace MikuSB.GameServer.Command.Commands;

/// <summary>
/// 神经调理（疗愈中心）存档修复 / 一键满级
/// （2026-11-13 新增，修复记录第 272 节）。
///
/// /massagerepair  — 幂等修复：把「疗愈评级」补写进 24+难度 的低 3 位（客户端判定五星奖励就靠这里）、
///                   补发已达成五星的达成奖励、按历史次数补算一次经验。
/// /massagemax [n] — 直接把调理等级写满（默认 15 级）、级内经验清零；等级奖励不碰，
///                   由玩家进疗愈中心按正常流程自己领（2026-11-28 起不再代发）。
/// </summary>
[CommandInfo("massagerepair", "Repair massage stars/exp and grant reached 5-star rewards.", "Usage: /massagerepair  (append @uid)", new string[]
{
	"massagefix",
	"massagestar",
	"massagestars"
}, new PermEnum[]
{
	PermEnum.Admin,
	PermEnum.Support
})]
public class CommandMassageRepair : ICommands
{
	[CommandDefault]
	public async ValueTask Run(CommandArg arg)
	{
		if (!(await arg.CheckOnlineTarget()))
		{
			return;
		}
		PlayerInstance player = arg.Target.Player;
		NtfSyncPlayer sync = new NtfSyncPlayer();
		string result = await HouseMassageHelper.RepairAsync(arg.Target, sync);
		await player.SendPacket(1004, sync);
		await CallGSRouter.SendScript(arg.Target, "", "{}", sync);
		DatabaseHelper.SaveDatabaseType(player.Data);
		await arg.SendMsg($"massagerepair: {result}（uid {player.Uid}）。重开疗愈中心即可看到星级奖励已领、经验条已补。");
	}
}

/// <summary>
/// 神经调理一键满级：只写等级、级内经验清零，不动等级奖励位图、也不发奖
/// （2026-11-28 按用户要求改；原「15 档奖励全发」的做法作废，奖励改成进游戏在疗愈中心自己领）。
/// </summary>
[CommandInfo("massagemax", "Set massage level (default max 15); level rewards are left for in-game claiming.", "Usage: /massagemax [level=15]  (append @uid)", new string[]
{
	"massagelevelmax",
	"massagelvmax"
}, new PermEnum[]
{
	PermEnum.Admin,
	PermEnum.Support
})]
public class CommandMassageMax : ICommands
{
	[CommandDefault]
	public async ValueTask Run(CommandArg arg)
	{
		if (!(await arg.CheckOnlineTarget()))
		{
			return;
		}
		PlayerInstance player = arg.Target.Player;
		int max = HouseMassageHelper.MaxLevel;
		int target = max;
		int want = arg.GetInt(0);
		if (want >= 1 && want <= max)
		{
			target = want;
		}
		int oldLevel = Math.Max(1, (int)player.Attributes.GetValue(101u, HouseMassageHelper.LevelSid));
		int oldExp = (int)player.Attributes.GetValue(101u, HouseMassageHelper.ExpSid);
		NtfSyncPlayer sync = new NtfSyncPlayer();
		player.Attributes.Set(101u, HouseMassageHelper.LevelSid, (uint)target);
		player.Attributes.SyncTo(sync, 101u, HouseMassageHelper.LevelSid, (uint)target);
		player.Attributes.Set(101u, HouseMassageHelper.ExpSid, 0u);
		player.Attributes.SyncTo(sync, 101u, HouseMassageHelper.ExpSid, 0u);
		// 等级奖励（10003 位图 + 发物品）本次一概不碰：玩家进疗愈中心按正常流程自己领。
		await player.SendPacket(1004, sync);
		await CallGSRouter.SendScript(arg.Target, "", "{}", sync);
		DatabaseHelper.SaveDatabaseType(player.Data);
		await arg.SendMsg($"massagemax: 调理等级 Lv{oldLevel}(exp {oldExp}) -> Lv{target}(exp 0)，满级 Lv{max}；等级奖励未动，1~{target} 档可在疗愈中心自己领。uid {player.Uid}。");
	}
}
