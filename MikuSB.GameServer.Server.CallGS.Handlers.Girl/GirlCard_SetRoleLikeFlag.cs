using System.Text.Json;
using System.Threading.Tasks;
using MikuSB.Database;
using MikuSB.Database.Character;
using MikuSB.Enums.Item;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;

namespace MikuSB.GameServer.Server.CallGS.Handlers.Girl;

/// <summary>
/// 角色卡「喜欢 / 取消喜欢」（客户端 UMG.Role.RoleCard:Req_SetRoleLikeFlag）。
///
/// 客户端发 {nCardID=卡 Guid, nFlag=1 喜欢 / 0 取消}：
///   1 → 卡角标 FLAG_ROLE_LIKE(64)，取消 → 退回 FLAG_READED(4)，
///   界面 umg_role:UpdateRoleLikeFlag 只按 HasFlag(FLAG_ROLE_LIKE) 切心形图标。
///
/// 【第 616 节】原实现是整体赋值 cardData.Flag = 64 / 4，会把
/// 快捷爆发「离场模式」的 FLAG_LEAVE(8) 一起抹掉 —— 玩家先设了离场，
/// 再点一次喜欢（或取消喜欢），离场设置就没了。
/// 这里改成「主状态 + 保留 LEAVE 位」，并补上落库（原来只推包不存盘）。
/// </summary>
[CallGSApi("GirlCard_SetRoleLikeFlag")]
public class GirlCard_SetRoleLikeFlag : ICallGSHandler
{
	/// <summary>客户端 Item.FLAG_LEAVE = 8（服务端枚举里没有同名项，按位写）。</summary>
	private const int FlagLeave = 8;

	public async Task Handle(Connection connection, string param, ushort seqNo)
	{
		PlayerInstance player = connection.Player;
		SetRoleLikeFlagParam girlData = JsonSerializer.Deserialize<SetRoleLikeFlagParam>(param);
		if (girlData != null)
		{
			CharacterInfo cardData = player.CharacterManager.GetCharacterByGUID(girlData.CardId);
			if (cardData != null)
			{
				int core = (girlData.Flag == 1)
					? (int)ItemFlagEnum.FLAG_ROLE_LIKE
					: (int)ItemFlagEnum.FLAG_READED;
				int leave = (int)cardData.Flag & FlagLeave;
				int newFlag = core | leave;
				if (newFlag != (int)cardData.Flag)
				{
					cardData.Flag = (ItemFlagEnum)newFlag;
					DatabaseHelper.SaveDatabaseType(player.CharacterManager.CharacterData);
				}
				NtfSyncPlayer sync = new NtfSyncPlayer
				{
					Items = { cardData.ToProto() }
				};
				await CallGSRouter.SendScript(connection, "GirlCard_SetRoleLikeFlag", "{}", sync);
			}
		}
	}
}
