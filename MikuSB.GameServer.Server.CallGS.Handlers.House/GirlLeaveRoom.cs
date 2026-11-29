using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MikuSB.GameServer.Game.Activity;
using MikuSB.Proto;

namespace MikuSB.GameServer.Server.CallGS.Handlers.House;

[HouseFunc("GirlLeaveRoom")]
public class GirlLeaveRoom : IHouseFuncHandler
{
	public async Task Handle(Connection connection, string param)
	{
		JsonObject root = HouseJson.ParseObject(param);
		if (root != null)
		{
			HouseJson.NumField(root, "BedroomId");
			int girlId = HouseJson.NumField(root, "GirlId");
			NtfSyncPlayer sync = new NtfSyncPlayer();
			if (girlId > 0)
			{
				await HouseAttr.ClearGirlSlotsAsync(connection, girlId, sync);
				await HouseAttr.SetAsync(connection, HouseAttr.GirlRoomNumSid(girlId), 100u, sync);
				// 第 607 节：退寝后刷新活动任务的入住人数（只升不降，不会让已完成的退回）。
				ActivityQuestService.Refresh(connection.Player, sync, 123);
			}
			await CallGSRouter.SendScript(connection, "House_Request", HouseRequestScript.Synthesize(root), sync);
		}
	}
}
