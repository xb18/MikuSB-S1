using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MikuSB.Database;
using MikuSB.Proto;

namespace MikuSB.GameServer.Server.CallGS.Handlers.House;

[HouseFunc("ReadGirlLoveStory")]
public class ReadGirlLoveStory : IHouseFuncHandler
{
	public async Task Handle(Connection connection, string param)
	{
		JsonObject root = HouseJson.ParseObject(param);
		if (root == null)
		{
			return;
		}
		int girlId = HouseJson.NumField(root, "GirlId");
		int index = HouseJson.NumField(root, "Index");
		NtfSyncPlayer sync = new NtfSyncPlayer();
		JsonArray reward = new JsonArray();
		if (girlId > 0 && index >= 0 && index <= 30)
		{
			reward = await HouseLoveStoryRewards.Claim(connection, girlId, index, sync);
			// 第 629 节：原来只有「这次真发了奖励」才置已读位。GM 号上这些剧情的奖励
			// 早就领过了，Claim 返回空数组 → 位永远不置 → 客户端一直认为「有新剧情没看」，
			// 少女头顶的「!!」气泡点多少遍都消不掉。
			// 官服口径是「看过即已读」，奖励只发一次，两者互不影响。
			if (reward.Count > 0 || HouseLoveStoryRewards.CanRead(connection.Player, girlId, index))
			{
				uint sid = (uint)(girlId * 50 + 2);
				uint prev = HouseAttr.Read(connection.Player, sid);
				uint mask = (uint)(1 << index);
				if ((prev & mask) == 0u)
				{
					await HouseAttr.SetAsync(connection, sid, prev | mask, sync, deleteIfZero: false, sendImmediate: true);
				}
			}
		}
		JsonObject rsp = new JsonObject
		{
			["GirlId"] = girlId,
			["Index"] = index,
			["tbReward"] = reward,
			["FuncName"] = "ReadGirlLoveStorySuccess"
		};
		DatabaseHelper.SaveDatabaseType(connection.Player.Data);
		await CallGSRouter.SendScript(connection, "House_Request", HouseRequestScript.Success(rsp), sync);
	}
}
