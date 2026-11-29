using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MikuSB.Database;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;
using MikuSB.Util;

namespace MikuSB.GameServer.Server.CallGS.Handlers.House;

/// <summary>
/// 基地「自定义展示墙」保存布局（2026-11-29 新增，修复记录第 614 节）。
///
/// 客户端界面：House.CustomWall.HouseCustomWall + UMG\House\CustomWall\umg_dorm_customwall。
/// 点「保存」时 Confirm 先按 pFurniture 收集有效项，再 HouseCustomWall:SaveWallLayout 发：
///   House_Request {"FuncName":"CustomWallSave","nWallId":1,"tbLayout":[[37,42]]}
/// 实测报文（15:05:58）：{"tbLayout":[[37,42]],"FuncName":"CustomWallSave","nWallId":1}
///   37 = 物品模板 id（tbItemConf 里有 37：nWidth=4 nHeight=2 nPageId=2），
///   42 = 摆放位置序号。每项就是 {nTmpId, nPos}。
///
/// 存储：客户端 HouseStorage:GetCustomWallAttr(idx) → me:GetAttribute(101, 19000 + idx)，
/// 其中 HouseCustomWallStart=19000、nItemMax=100、nAttr_End=1000。
/// 探针实测 GetWallLayout(1) 依次读 idx = 0..99（即属性 101.19000~101.19099），
/// 每格一个 uint：低 16 位 = 物品 id、高 16 位 = 位置序号。
///   GetBits(v,0,15) → layout[i][1]（物品），GetBits(v,16,31) → layout[i][2]（位置）。
///   例：物品 37、位置 42 → 0x002A0025。
///
/// 旧服务端没有这个 FuncName 的处理器，House_Request 兜底把请求原样合成 bSuccess 回包，
/// 客户端以为存好了，属性一条没写 —— 于是关掉界面再进来、或者点保存后重读都是空的。
/// </summary>
[HouseFunc("CustomWallSave")]
public class CustomWallSave : IHouseFuncHandler
{
	private static readonly Logger Logger = new Logger("CustomWall");

	/// <summary>HouseStorage.HouseCustomWallStart：自定义墙属性区段起点。</summary>
	private const uint AttrStart = 19000u;

	/// <summary>HouseCustomWall.nItemMax：每面墙的物品格数，也是相邻墙的区段跨度。</summary>
	private const int ItemMax = 100;

	public async Task Handle(Connection connection, string param)
	{
		PlayerInstance? player = connection.Player;
		if (player == null)
		{
			return;
		}
		JsonObject? root = HouseJson.ParseObject(param);
		if (root == null)
		{
			return;
		}
		int wallId = HouseJson.NumField(root, "nWallId");
		if (wallId <= 0)
		{
			wallId = 1;
		}
		int baseIdx = (wallId - 1) * ItemMax;

		// tbLayout 每项是 [物品模板 id, 位置序号]，槽序沿用客户端发来的顺序。
		Dictionary<int, uint> layout = new Dictionary<int, uint>();
		if (root["tbLayout"] is JsonArray items)
		{
			int slot = 0;
			foreach (JsonNode? node in items)
			{
				if (slot >= ItemMax)
				{
					break;
				}
				if (node is JsonArray pair && pair.Count >= 2)
				{
					int tmpId = HouseJson.ToInt(pair[0]);
					int pos = HouseJson.ToInt(pair[1]);
					if (tmpId != 0 || pos != 0)
					{
						layout[slot] = (uint)((tmpId & 0xFFFF) | ((pos & 0xFFFF) << 16));
					}
				}
				slot++;
			}
		}

		NtfSyncPlayer sync = new NtfSyncPlayer();
		int written = 0;
		for (int i = 0; i < ItemMax; i++)
		{
			uint sid = AttrStart + (uint)(baseIdx + i);
			uint oldVal = HouseAttr.Read(player, sid);
			uint newVal = layout.TryGetValue(i, out uint val) ? val : 0u;
			if (oldVal == newVal)
			{
				continue;
			}
			await HouseAttr.SetAsync(connection, sid, newVal, sync, deleteIfZero: newVal == 0u);
			written++;
		}
		DatabaseHelper.SaveDatabaseType(player.Data);

		Logger.Info($"[CW] wall={wallId} items={layout.Count} wrote={written} "
			+ $"base={AttrStart + (uint)baseIdx}");

		// 客户端 HouseCustomWall:SaveRsp 读 rsp.nWallId 重新 GetWallLayout(force)、
		// 弹「保存成功」并关窗；不带这个字段会直接 return，界面就停在原地。
		JsonObject rsp = new JsonObject
		{
			["FuncName"] = "CustomWallSave",
			["nWallId"] = wallId,
			["tbLayout"] = root["tbLayout"]?.DeepClone()
		};
		await CallGSRouter.SendScript(connection, "House_Request", HouseRequestScript.Success(rsp), sync);
	}
}
