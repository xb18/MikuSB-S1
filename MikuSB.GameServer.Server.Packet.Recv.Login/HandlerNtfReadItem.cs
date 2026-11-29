using System.Threading.Tasks;
using MikuSB.Database;
using MikuSB.Database.Character;
using MikuSB.Database.Inventory;
using MikuSB.Enums.Item;
using MikuSB.GameServer.Game.Inventory;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;

namespace MikuSB.GameServer.Server.Packet.Recv.Login;

/// <summary>
/// 客户端上报「已读」（Opcode 1015，客户端 Item.Read 发的批量 id）。
///
/// 第 616 节两处修正：
///   1) 物品只置 FLAG_READED 位，不能整体赋值 —— 否则会把 FLAG_LOCK 等标记清掉。
///   2) 角色卡不在 InventoryData.Items 里（角色卡是 character_data 的 CharacterInfo），
///      原来查不到就直接跳过，导致角色列表的未读红点永远消不掉。
///      现在物品查不到时再按 Guid 找角色卡，置 READED 位并落库。
/// </summary>
[Opcode(1015)]
public class HandlerNtfReadItem : Handler
{
	public override async Task OnHandle(Connection connection, byte[] data, ushort seqNo)
	{
		IDArray req = IDArray.Parser.ParseFrom(data);
		PlayerInstance player = connection.Player;
		InventoryManager inv = player?.InventoryManager;
		if (inv == null)
		{
			return;
		}
		bool changed = false;
		bool charChanged = false;
		foreach (ulong rawId in req.Ids)
		{
			uint id = (uint)rawId;
			if (inv.InventoryData.Items.TryGetValue(id, out BaseGameItemInfo item))
			{
				if ((item.Flag & ItemFlagEnum.FLAG_READED) == 0)
				{
					item.Flag |= ItemFlagEnum.FLAG_READED;
					changed = true;
				}
				continue;
			}
			CharacterInfo card = player.CharacterManager?.GetCharacterByGUID(id);
			if (card != null && (card.Flag & ItemFlagEnum.FLAG_READED) == 0)
			{
				card.Flag |= ItemFlagEnum.FLAG_READED;
				charChanged = true;
			}
		}
		if (changed)
		{
			DatabaseHelper.SaveDatabaseType(inv.InventoryData);
		}
		if (charChanged)
		{
			DatabaseHelper.SaveDatabaseType(player.CharacterManager.CharacterData);
		}
		await Task.CompletedTask;
	}
}
