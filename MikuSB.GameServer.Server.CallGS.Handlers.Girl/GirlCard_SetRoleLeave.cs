using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Text.Json;
using System.Threading.Tasks;
using MikuSB.Database;
using MikuSB.Database.Character;
using MikuSB.Enums.Item;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;
using MikuSB.Util;

namespace MikuSB.GameServer.Server.CallGS.Handlers.Girl;

/// <summary>
/// 角色卡「快捷爆发：驻场 / 离场」切换（第 615 节）。
///
/// 客户端界面：角色技能详情里的「快捷爆发」两个按钮（UMG\Role\Widget\uw_role_skill_tips）。
///   点按钮 → UMG.Role.RoleCard:SetRoleLeave(Card, bLeave)
///          → 本地先改按钮状态并弹「已切换为快捷使用爆发技后离场」
///          → me:CallGS("GirlCard_SetRoleLeave", {tbID={卡 Guid}, nValue=1 离场 / 0 驻场})
///
/// 存储位置就是角色卡自己的 Item.Flag 位，客户端常量（探针读 _G.Item）：
///   FLAG_USE=1 / FLAG_LOCK=2 / FLAG_READED=4 / **FLAG_LEAVE=8** /
///   FLAG_WEAPON_DEFAULT=16 / FLAG_WEAPON_AUDIO=32 / FLAG_ROLE_LIKE=64
/// 界面刷新走 pCard:HasFlag(Item.FLAG_LEAVE)（uw_role_skill_tips:UpdetaSwitchBtn）。
///
/// 旧服务端没有这个接口，请求落在路由默认分支、回一个空成功包：
/// 客户端提示照弹，但库里 Flag 一位没变，关掉界面重开又回到「驻场」。
///
/// 注意：Flag 是位掩码，只能改第 3 位，不能整体覆盖 ——
/// 否则会顺手把 FLAG_READED(4) / FLAG_ROLE_LIKE(64) 抹掉。
/// </summary>
[CallGSApi("GirlCard_SetRoleLeave")]
public class GirlCard_SetRoleLeave : ICallGSHandler
{
	private static readonly Logger Logger = new Logger("RoleLeave");

	/// <summary>客户端 Item.FLAG_LEAVE = 8（服务端枚举里没有同名项，按位写）。</summary>
	private const int FlagLeave = 8;

	public async Task Handle(Connection connection, string param, ushort seqNo)
	{
		PlayerInstance? player = connection.Player;
		if (player == null)
		{
			return;
		}
		SetRoleLeaveParam? req;
		try
		{
			req = JsonSerializer.Deserialize<SetRoleLeaveParam>(param);
		}
		catch
		{
			req = null;
		}
		if (req?.CardIds == null || req.CardIds.Count == 0)
		{
			await CallGSRouter.SendScript(connection, "GirlCard_SetRoleLeave", "{\"sErr\":\"error.BadParam\"}");
			return;
		}

		bool wantLeave = req.Value == 1;
		NtfSyncPlayer sync = new NtfSyncPlayer();
		int changed = 0;
		foreach (uint guid in req.CardIds)
		{
			CharacterInfo? card = player.CharacterManager.GetCharacterByGUID(guid);
			if (card == null)
			{
				continue;
			}
			int oldFlag = (int)card.Flag;
			int newFlag = wantLeave ? (oldFlag | FlagLeave) : (oldFlag & ~FlagLeave);
			if (newFlag == oldFlag)
			{
				continue;
			}
			card.Flag = (ItemFlagEnum)newFlag;
			sync.Items.Add(card.ToProto());
			changed++;
		}

		if (changed > 0)
		{
			DatabaseHelper.SaveDatabaseType(player.CharacterManager.CharacterData);
		}
		Logger.Info($"[RoleLeave] uid={player.Uid} ids={string.Join(",", req.CardIds)} "
			+ $"leave={wantLeave} changed={changed}");

		await CallGSRouter.SendScript(connection, "GirlCard_SetRoleLeave", "{}", sync);
	}

	internal sealed class SetRoleLeaveParam
	{
		/// <summary>要改的角色卡 Guid 列表（批量切换时一次带多张）。</summary>
		[JsonPropertyName("tbID")]
		public List<uint> CardIds { get; set; } = new List<uint>();

		/// <summary>1 = 离场，0 = 驻场。</summary>
		[JsonPropertyName("nValue")]
		public int Value { get; set; }
	}
}
