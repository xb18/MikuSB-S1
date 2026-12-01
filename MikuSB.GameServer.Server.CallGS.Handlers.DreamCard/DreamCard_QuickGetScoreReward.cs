using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MikuSB.Database;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;

namespace MikuSB.GameServer.Server.CallGS.Handlers.DreamCard;

/// <summary>
/// 第 632 节：纷愿绮梦「挑战积分奖励」领取。
/// 客户端 DoGetScoreMission 发 {"nId": 挑战期, "tbIdList":[奖励 id...]}；
/// 判定用客户端那套时间窗自己算当前期（不信请求里的 nId），
/// 门槛 NeedScore 与本期积分比较，领取标记同样写属性 153。
/// </summary>
[CallGSApi("DreamCard_QuickGetScoreReward")]
public class DreamCard_QuickGetScoreReward : ICallGSHandler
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
		JsonArray flat = await DreamCardRewardService.ClaimScoreAsync(player, DreamCardRewardService.ReadIds(request["tbIdList"]), sync);
		DatabaseHelper.SaveDatabaseType(player.Data);
		await CallGSRouter.SendScript(connection, "DreamCard_QuickGetScoreReward", new JsonObject { ["tbAwards"] = flat }.ToJsonString(), sync);
	}
}
