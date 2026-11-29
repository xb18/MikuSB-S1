using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MikuSB.Data;
using MikuSB.Data.Excel;
using MikuSB.Database;
using MikuSB.Database.Inventory;
using MikuSB.GameServer.Game.Player;
using MikuSB.GameServer.Server.Packet.Send.Misc;
using MikuSB.Proto;
using MikuSB.Util;

namespace MikuSB.GameServer.Server.Packet.Recv.Inventory;

/// <summary>
/// 使用背包道具（ReqUseItem = 9）。
///
/// 2026-11-28 新增（修复记录第 602 节）。此前后台日志是
///   Recv: ReqUseItem(9) {"id":"100508","count":1}
///   [ERROR] No handler found for ReqUseItem(9)
/// 也就是服务端压根没有这个协议的处理器，客户端在体力页面 / 背包点「使用」后
/// 遮罩就一直转圈（看起来是卡加载，其实是死等同步）。
///
/// 关键事实（反查 Game.exe 的 proto 描述符）：客户端只定义了 ReqUseItem，
/// 没有任何 RspUseItem —— 字符串 RspUseItem 在 Game.exe 里出现 0 次。
/// 所以关遮罩靠的是随后的 NtfSyncPlayer(1004)，里面必须有这一格道具的变化。
/// 因此本处理器**每一条请求都必定改动道具数量**并回填 sync.Items，
/// 绝不允许出现「什么都没变、只回一个空包」的分支（那正是遮罩卡死的原因）。
///
/// 目前只处理巴德尔试剂这一类（others.json 里 LuaType=vigor_box）：
///   中瓶 Param1=30、大瓶 Param1=60，扣一瓶加对应体力。
/// 体力允许溢出上限（与第 229 节数据金买体力同一口径）：满 240 时用一瓶大瓶变 300，
/// 否则只能拒绝使用，而拒绝就会回到「没有变化 → 遮罩卡死」的死路。
/// 其它 LuaType 一律只回包不消耗，避免把背包里别的东西误扣掉。
/// </summary>
[Opcode(9)]
public class HandlerReqUseItem : Handler
{
	private static readonly Logger Log = new Logger("ReqUseItem");

	public override async Task OnHandle(Connection connection, byte[] data, ushort seqNo)
	{
		PlayerInstance player = connection.Player;
		uint uniqueId = 0u;
		uint count = 0u;
		try
		{
			ReqUseItem req = ReqUseItem.Parser.ParseFrom(data);
			uniqueId = (uint)req.Id;
			count = req.Count;
		}
		catch (Exception ex)
		{
			Log.Warn("ReqUseItem parse fail: " + ex.Message);
		}
		if (count == 0u)
		{
			count = 1u;
		}
		if (count > 999u)
		{
			count = 999u;
		}

		bool used = false;
		bool found = false;
		BaseGameItemInfo item = null;
		NtfSyncPlayer sync = new NtfSyncPlayer();
		if (player != null && uniqueId != 0u)
		{
			InventoryData inv = player.InventoryManager.InventoryData;
			if (inv.Items.TryGetValue(uniqueId, out BaseGameItemInfo target) && target.ItemCount > 0u)
			{
				item = target;
				found = true;
				if (count > item.ItemCount)
				{
					count = item.ItemCount;
				}
				if (GameData.OtherItemByFullId.TryGetValue(item.TemplateId, out OtherItemExcel cfg) && cfg != null && cfg.LuaType == "vigor_box" && cfg.Param1 != 0)
				{
					uint before = player.Data.Vigor;
					player.AddCurrency(4u, cfg.Param1 * count, sync, allowVigorOverflow: true);
					item.ItemCount -= count;
					if (item.ItemCount == 0u)
					{
						inv.Items.Remove(uniqueId);
					}
					used = true;
					Log.Info($"ReqUseItem uid={player.Uid} vigor_box id={uniqueId} -{count} 体力 {before}->{player.Data.Vigor}");
				}
				else
				{
					Log.Warn($"ReqUseItem uid={player.Uid} id={uniqueId} 未支持的道具类型（LuaType={cfg?.LuaType}），只回包不消耗");
				}
				// 数量变了一定要回填，客户端靠这个关遮罩（Game.exe 里没有 RspUseItem）。
				// 认不出类型的也照样回填这一格，至少让客户端有包可收，不至于死等。
				sync.Items.Add(item.ToProto());
			}
			else
			{
				Log.Warn($"ReqUseItem uid={player.Uid} id={uniqueId} 背包中不存在或数量为 0");
			}
		}

		await connection.SendPacket(10, seqNo);
		if (found && player != null)
		{
			// 背包同步走 PacketNtfCallScript（1010 + ExtraSync.Items），这是全仓发/扣道具
			// 唯一被验证有效的通道（InventoryManager.AddSuppliesItem 就是这条路，
			// 第 237 节 GM 发代币不刷新也是这个问题）。只发 1004.Items 客户端不动。
			await player.SendPacket(new PacketNtfCallScript(new List<BaseGameItemInfo>(1) { item }));
			await player.SendPacket(1004, sync);
			if (used)
			{
				DatabaseHelper.SaveDatabaseType(player.InventoryManager.InventoryData);
				DatabaseHelper.SaveDatabaseType(player.Data);
			}
		}
	}
}
