using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using MikuSB.Database;
using MikuSB.Database.Character;
using MikuSB.Database.Inventory;
using MikuSB.GameServer.Game.Inventory;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;
using MikuSB.Util;

namespace MikuSB.GameServer.Server.CallGS.Handlers.Weapon;

[CallGSApi("Weapon_Replace")]
public class Weapon_Replace : ICallGSHandler
{
	public async Task Handle(Connection connection, string param, ushort seqNo)
	{
		PlayerInstance player = connection.Player;
		WeaponReplaceParam req = JsonSerializer.Deserialize<WeaponReplaceParam>(param);
		CharacterInfo cardData = ((req == null) ? null : player.CharacterManager.GetCharacterByGUID((uint)req.CardId));
		GameWeaponInfo newWeapon = ((req == null) ? null : player.InventoryManager.GetWeaponItem((uint)req.Id));
		if (cardData != null && newWeapon != null)
		{
			uint oldWeaponId = cardData.WeaponUniqueId;
			GameWeaponInfo oldWeapon = ((oldWeaponId == 0) ? null : player.InventoryManager.GetWeaponItem(oldWeaponId));
			// 第 627 节：武器是唯一实例，一把只能挂在一个角色身上。官服口径是「交换」——
			// 客户端文案写着「此装备已被%s装备，是否交换？」/「…交换该武器后外观将自动取消…」，
			// 所以原主人要拿到这张卡换下来的那把（新角色空手时才真的空着）。
			// 原版这里只改了自己那张卡，没管新武器原来挂在谁身上，于是两个角色指向同一条
			// WeaponUniqueId，界面上就成了「一把枪两人共用」。
			CharacterInfo previousOwner = null;
			if (newWeapon.EquipAvatarId != 0 && newWeapon.EquipAvatarId != cardData.Guid)
			{
				previousOwner = player.CharacterManager.GetCharacterByGUID(newWeapon.EquipAvatarId);
			}
			if (previousOwner == null || previousOwner.Guid == cardData.Guid)
			{
				// EquipAvatarId 不可信（历史脏数据 / 交换后没回写）时，按卡表再找一次。
				previousOwner = null;
				foreach (CharacterInfo other in player.CharacterManager.CharacterData.Characters)
				{
					if (other.Guid != cardData.Guid && other.WeaponUniqueId == newWeapon.UniqueId)
					{
						previousOwner = other;
						break;
					}
				}
			}
			GameWeaponInfo swappedOut = ((oldWeapon != null && oldWeapon.UniqueId != newWeapon.UniqueId) ? oldWeapon : null);
			if (previousOwner != null)
			{
				previousOwner.WeaponUniqueId = swappedOut?.UniqueId ?? 0u;
				if (swappedOut != null)
				{
					swappedOut.EquipAvatarId = previousOwner.Guid;
				}
			}
			cardData.WeaponUniqueId = newWeapon.UniqueId;
			newWeapon.EquipAvatarId = cardData.Guid;
			if (swappedOut != null && previousOwner == null)
			{
				swappedOut.EquipAvatarId = 0u;
			}
			// 第 639 节：EquipAvatarId 变了，FLAG_USE 必须跟着变 —— 客户端材料列表按它过滤，
			// 不写这一位玩家就能选中已装备的武器，提交后被服务端拒绝。
			List<uint> cardWeaponIds = new List<uint>();
			foreach (CharacterInfo card in player.CharacterManager.CharacterData.Characters)
			{
				cardWeaponIds.Add(card.WeaponUniqueId);
			}
			HashSet<uint> equippedIds = WeaponEquipFlag.CollectEquippedWeaponIds(cardWeaponIds);
			List<GameWeaponInfo> flagChanged = new List<GameWeaponInfo>();
			if (WeaponEquipFlag.Sync(newWeapon, equippedIds))
			{
				flagChanged.Add(newWeapon);
			}
			if (swappedOut != null && WeaponEquipFlag.Sync(swappedOut, equippedIds))
			{
				flagChanged.Add(swappedOut);
			}
			DatabaseHelper.SaveDatabaseType(player.CharacterManager.CharacterData);
			DatabaseHelper.SaveDatabaseType(player.InventoryManager.InventoryData);
			NtfSyncPlayer sync = new NtfSyncPlayer
			{
				Items = { cardData.ToProto() }
			};
			if (previousOwner != null)
			{
				sync.Items.Add(previousOwner.ToProto());
			}
			foreach (GameWeaponInfo changedWeapon in flagChanged)
			{
				sync.Items.Add(changedWeapon.ToProto());
			}
			if (previousOwner != null)
			{
				Logger.GetByClassName().Info($"Weapon {newWeapon.UniqueId} moved from card {previousOwner.Guid} to card {cardData.Guid} for uid={player.Uid}.");
			}
			await CallGSRouter.SendScript(connection, "Weapon_Replace", "{}", sync);
		}
		else
		{
			await CallGSRouter.SendScript(connection, "Weapon_Replace", "{}");
		}
	}
}
