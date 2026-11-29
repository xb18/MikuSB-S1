using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using MikuSB.Database;
using MikuSB.Database.Character;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;

namespace MikuSB.GameServer.Server.CallGS.Handlers.SupporterCard;

[CallGSApi("SupporterCard_Equip")]
public class SupporterCard_Equip : ICallGSHandler
{
	public async Task Handle(Connection connection, string param, ushort seqNo)
	{
		PlayerInstance player = connection.Player;
		SupporterCardEquipParam req = JsonSerializer.Deserialize<SupporterCardEquipParam>(param);
		if (req == null)
		{
			await CallGSRouter.SendScript(connection, "Logistics_Equip", "{}");
			return;
		}
		// 调离：客户端同样走 SupporterCard_Equip，只是 Model=ON_LOGISCARD_UNLOAD、beEqId 为要卸掉的卡。
		// 这种请求允许 beEqId 为 0（此时按 EqSlot 清槽位），所以不能在下面按「卡 id 不能为 0」提前挡掉。
		bool unload = string.Equals(req.Model, "ON_LOGISCARD_UNLOAD", System.StringComparison.OrdinalIgnoreCase);
		if (req.CardId == 0 || (req.SupportCardUid == 0 && !unload))
		{
			await CallGSRouter.SendScript(connection, "Logistics_Equip", "{}");
			return;
		}
		CharacterInfo card = player.CharacterManager.GetCharacterByGUID((uint)req.CardId);
		if (card == null)
		{
			await CallGSRouter.SendScript(connection, "Logistics_Equip", "{}");
			return;
		}
		uint slot = GetTeamIndex(teamIndex: card.SupportTeamIndex, slot: (uint)req.EqSlot);
		if (unload)
		{
			// 调离：把这张卡从该角色的所有槽位（含第 2/3 队的 7~12）里摘掉。
			// 早期版本不分模型，一律当成装备写回，等于原样覆盖，所以界面点了没反应。
			uint targetUid = (uint)req.SupportCardUid;
			List<uint> hitKeys = new List<uint>();
			if (targetUid != 0)
			{
				foreach (KeyValuePair<uint, uint> kv in card.SupportSlots)
				{
					if (kv.Value == targetUid)
					{
						hitKeys.Add(kv.Key);
					}
				}
			}
			else if (card.SupportSlots.ContainsKey(slot))
			{
				hitKeys.Add(slot);
			}
			if (hitKeys.Count > 0)
			{
				foreach (uint key in hitKeys)
				{
					card.SupportSlots.Remove(key);
				}
				DatabaseHelper.SaveDatabaseType(player.CharacterManager.CharacterData);
			}
			NtfSyncPlayer syncUnload = new NtfSyncPlayer
			{
				Items = { card.ToProto() }
			};
			await CallGSRouter.SendScript(connection, "Logistics_Equip", "{}", syncUnload);
			return;
		}
		if (!req.Force && req.CurrentEquippedUid != 0 && card.SupportSlots.TryGetValue(slot, out var existing) && existing != 0)
		{
			await CallGSRouter.SendScript(connection, "Logistics_Confirm", "{}");
			return;
		}
		card.SupportSlots[slot] = (uint)req.SupportCardUid;
		DatabaseHelper.SaveDatabaseType(player.CharacterManager.CharacterData);
		NtfSyncPlayer sync = new NtfSyncPlayer
		{
			Items = { card.ToProto() }
		};
		string responseApi = (string.IsNullOrEmpty(req.Model) ? "Logistics_Change" : "Logistics_Equip");
		await CallGSRouter.SendScript(connection, responseApi, "{}", sync);
	}

	private uint GetTeamIndex(uint slot, uint teamIndex)
	{
		return teamIndex switch
		{
			1u => slot, 
			2u => slot + 7, 
			3u => slot + 10, 
			_ => slot, 
		};
	}
}
