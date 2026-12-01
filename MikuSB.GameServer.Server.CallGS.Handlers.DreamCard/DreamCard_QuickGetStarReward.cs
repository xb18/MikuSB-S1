using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MikuSB.Database;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;

namespace MikuSB.GameServer.Server.CallGS.Handlers.DreamCard;

/// <summary>
/// 第 632 节：纷愿绮梦「星级奖励」领取。
/// 客户端 DoGetStarMission 发 {"tbIdList":[奖励 id...]}（一维），
/// 判定是累计星数 ≥ star_reward.json 的 NeedScore，领取标记写属性 153。
/// 之前服务端没有这个 api，客户端每点一次只收到 ui.TxtNotOpen。
/// </summary>
[CallGSApi("DreamCard_QuickGetStarReward")]
public class DreamCard_QuickGetStarReward : ICallGSHandler
{
	public async Task Handle(Connection connection, string param, ushort seqNo)
	{
		PlayerInstance player = connection.Player;
		if (player == null)
		{
			return;
		}
		JsonObject request = (JsonNode.Parse(string.IsNullOrWhiteSpace(param) ? "{}" : param) as JsonObject) ?? new JsonObject();
		NtfSyncPlayer sync = new NtfSyncPlayer();
		JsonArray flat = await DreamCardRewardService.ClaimStarAsync(player, DreamCardRewardService.ReadIds(request["tbIdList"]), sync);
		DatabaseHelper.SaveDatabaseType(player.Data);
		await CallGSRouter.SendScript(connection, "DreamCard_QuickGetStarReward", new JsonObject { ["tbAwards"] = flat }.ToJsonString(), sync);
	}
}
