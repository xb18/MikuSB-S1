using System.Threading.Tasks;
using MikuSB.Database;
using MikuSB.Enums.Player;
using MikuSB.GameServer.Game.Player;
using MikuSB.GameServer.Server;
using MikuSB.GameServer.Server.CallGS;
using MikuSB.GameServer.Server.CallGS.Handlers.Riki;
using MikuSB.Proto;

namespace MikuSB.GameServer.Command.Commands;

/// <summary>
/// 图鉴全解锁（2026-11-28 新增，修复记录第 602 节）。
///
/// 语义：把 Resources/riki/Riki.json 里全部 1646 条（Type 1~13，含不计入 803 分母的
/// BGM 235 与 CG 347）一次性写进属性组 103 的位图，不再只限登录时自动解锁的那六类。
/// 与第 88~90 节的区别只在这里：那几节是「私服拿不到记录的类别登录时自动补」，
/// 本命令是 GM 面板上的手动兜底，新号 / 删过道具导致队员档案与时装缺格的号也能一次点满。
///
/// 幂等：已解锁的条目不会重复计数；返回 0 表示本来就是满的。
/// 不写红点位（sid+500）。
/// </summary>
[CommandInfo("rikiall", "Unlock every illustration (riki) entry for target.", "Usage: /rikiall  (append @uid)", new string[]
{
	"unlockriki",
	"rikiallunlock",
	"rikiunlockall"
}, new PermEnum[]
{
	PermEnum.Admin,
	PermEnum.Support
})]
public class CommandRikiAll : ICommands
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
		int changed = RikiHandbookService.UnlockAll(player, sync);
		if (changed > 0)
		{
			await player.SendPacket(1004, sync);
			await CallGSRouter.SendScript(arg.Target, "", "{}", sync);
			DatabaseHelper.SaveDatabaseType(player.Data);
			await arg.SendMsg($"rikiall: 图鉴新增解锁 {changed} 条（uid {player.Uid}），重开图鉴界面即可看到。");
		}
		else
		{
			await arg.SendMsg($"rikiall: 图鉴本来就是全解锁状态，没有新增（uid {player.Uid}）。");
		}
	}
}
