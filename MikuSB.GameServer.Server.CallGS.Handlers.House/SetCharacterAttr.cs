using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MikuSB.GameServer.Game.Activity;
using MikuSB.Proto;

namespace MikuSB.GameServer.Server.CallGS.Handlers.House;

[HouseFunc("SetCharacterAttr")]
public class SetCharacterAttr : IHouseFuncHandler
{
	/// <summary>基地温馨度 101.3100：低 11 位是等级。客户端升级后可能上报这里（Detail=62 Attr=0）。</summary>
	private const uint WarmLevelSid = 3100u;

	public async Task Handle(Connection connection, string param)
	{
		JsonObject root = HouseJson.ParseObject(param) ?? new JsonObject();
		int detail = HouseJson.NumField(root, "Detail");
		int attr = HouseJson.NumField(root, "Attr");
		int num = HouseJson.NumField(root, "Num");
		uint sid = (uint)(detail * 50 + attr);
		await HouseProgressHelper.SetAttr(connection, sid, (uint)num);
		// 第 608 节：温馨度升级后立刻把「闲情逸致」的 124 类任务（1410/1415）刷新到面板。
		// 原来只有登录时算一次，升级完还要重登才能看到进度变化。
		if (sid != WarmLevelSid || connection.Player == null)
		{
			return;
		}
		NtfSyncPlayer sync = new NtfSyncPlayer();
		ActivityQuestService.Refresh(connection.Player, sync, 124);
		await CallGSRouter.SendScript(connection, "House_Request", "{\"FuncName\":\"CharacterAttrChanged\"}", sync);
	}
}
