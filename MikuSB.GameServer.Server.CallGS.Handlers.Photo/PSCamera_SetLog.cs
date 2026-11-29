using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MikuSB.Database;
using MikuSB.GameServer.Server.CallGS.Handlers.House;
using MikuSB.Proto;

namespace MikuSB.GameServer.Server.CallGS.Handlers.Photo;

/// <summary>
/// 拍照记录（契影定格 / 照相馆）。
/// 第 610 节：活动「闲情逸致」的 20704「完成一次契影定格拍照」（Type 337）从来没人写，
/// 客户端 CompleteAchievement 的 AchType 又被旧处理器按 20100~20199 过滤掉，
/// 所以进度恒 0。这里在拍照上报时直接标完成（幂等，已领位不动）。
/// 报文样例（实测）：
///   {"MapId":30001,"Detail":[{"ActionId":1119902,"ID":99,...},{"ActionId":1101101,"ID":11,...}]}
/// Detail 是画面里的角色列表，契影定格是双人定格，正常都是 2 条；MapId 30001 是照相馆场景。
/// </summary>
[CallGSApi("PSCamera_SetLog")]
public class PSCamera_SetLog : ICallGSHandler
{
	private const int PhotoStudioMapId = 30001;

	public async Task Handle(Connection connection, string param, ushort seqNo)
	{
		if (connection.Player == null)
		{
			return;
		}
		JsonObject root = HouseJson.ParseObject(param);
		if (root == null)
		{
			return;
		}
		int mapId = HouseJson.NumField(root, "MapId");
		int actors = (root["Detail"] is JsonArray detail) ? detail.Count : 0;
		if (mapId != PhotoStudioMapId && actors < 2)
		{
			return;
		}
		NtfSyncPlayer sync = new NtfSyncPlayer();
		await HouseAchievementClaim.MarkCompleteAsync(connection, 20704, sync);
		DatabaseHelper.SaveDatabaseType(connection.Player.Data);
		// 第 611 节：属性写进内存/数据库了，但没把 sync 发出去 —— 客户端收不到
		// NtfSyncPlayer.Custom，活动界面就一直停在 0/1（重登才会变 1/1）。
		// 第 608 节 1408 缺 sync 是同一类错误，这里补一道 House_Request 回包。
		JsonObject rsp = new JsonObject
		{
			["FuncName"] = "PSCamera_SetLog"
		};
		await CallGSRouter.SendScript(connection, "House_Request", HouseRequestScript.Success(rsp), sync);
	}
}
