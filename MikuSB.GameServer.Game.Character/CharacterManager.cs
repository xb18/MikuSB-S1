using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MikuSB.Data;
using MikuSB.Data.Excel;
using MikuSB.Database;
using MikuSB.Database.Character;
using MikuSB.Database.Inventory;
using MikuSB.Database.Lineup;
using MikuSB.Enums.Item;
using MikuSB.GameServer.Game.Inventory;
using MikuSB.GameServer.Game.Player;
using MikuSB.GameServer.Server.Packet.Send.Misc;
using MikuSB.Proto;
using MikuSB.Util;
using MikuSB.Util.Extensions;

namespace MikuSB.GameServer.Game.Character;

public class CharacterManager(PlayerInstance player) : BasePlayerManager(player)
{
	public CharacterData CharacterData { get; } = DatabaseHelper.GetInstanceOrCreateNew<CharacterData>(player.Uid);

	public async ValueTask<CharacterInfo?> AddCharacter(ItemTypeEnum genre, uint detail, uint particular, uint level = 1u, uint star = 1u, bool sendPacket = true)
	{
		ulong characterId = GameResourceTemplateId.FromGdpl((uint)genre, detail, particular, 1u);
		if (CharacterData.Characters.Any((CharacterInfo a) => a.TemplateId == characterId))
		{
			return null;
		}
		CardExcel CharacterExcel = GameData.CardData.Values.FirstOrDefault((CardExcel x) => (ulong)x.Genre == (ulong)genre && x.Detail == detail && x.Particular == particular);
		if (CharacterExcel == null)
		{
			return null;
		}
		CharacterInfo character = new CharacterInfo
		{
			Guid = CharacterData.NextCharacterGuid++,
			TemplateId = characterId,
			Level = level,
			Exp = 0,
			Break = star,
			Timestamp = Extensions.GetUnixSec()
		};
		GameWeaponInfo weaponInfo = await Player.InventoryManager.AddWeaponItem((ItemTypeEnum)CharacterExcel.DefaultWeaponGPDL[0], CharacterExcel.DefaultWeaponGPDL[1], CharacterExcel.DefaultWeaponGPDL[2], CharacterExcel.DefaultWeaponGPDL[3]);
		if (weaponInfo != null)
		{
			character.WeaponUniqueId = weaponInfo.UniqueId;
		}
		GameSkinInfo skinItemGDPL = Player.InventoryManager.GetSkinItemGDPL(ItemTypeEnum.TYPE_CARD_SKIN, detail, particular, level);
		GameSkinInfo gameSkinInfo = skinItemGDPL;
		if (gameSkinInfo == null)
		{
			gameSkinInfo = await Player.InventoryManager.AddSkinItem(ItemTypeEnum.TYPE_CARD_SKIN, detail, particular, level);
		}
		GameSkinInfo skinInfo = gameSkinInfo;
		if (skinInfo != null)
		{
			character.SkinId = skinInfo.UniqueId;
		}
		if (sendPacket)
		{
			await Player.SendPacket(new PacketNtfCallScript(new List<CharacterInfo>(1) { character }));
		}
		CharacterData.Characters.Add(character);
		return character;
	}

	public CharacterInfo? GetCharacter(ulong TemplateId)
	{
		return CharacterData.Characters.Find((CharacterInfo Character) => Character.TemplateId == TemplateId);
	}

	public CharacterInfo? GetCharacterByGUID(uint guid)
	{
		return CharacterData.Characters.Find((CharacterInfo Character) => Character.Guid == guid);
	}

	public CharacterInfo? GetCharacterGDPL(ItemTypeEnum genre, int detail, int particular)
	{
		ulong templateId = GameResourceTemplateId.FromGdpl((uint)genre, (uint)detail, (uint)particular, 1u);
		return CharacterData.Characters.Find((CharacterInfo Character) => Character.TemplateId == templateId);
	}

	public void AddExperienceToLineup(uint amount, NtfSyncPlayer sync, uint lineupId = 0u)
	{
		if (amount == 0 || lineupId == 0 || !Player.LineupManager.LineupData.LineupInfo.TryGetValue((int)lineupId, out LineupDataInfo value))
		{
			return;
		}
		IEnumerable<uint> enumerable = new uint[3] { value.Member1, value.Member2, value.Member3 }.Where((uint x) => x != 0).Distinct();
		foreach (uint item in enumerable)
		{
			CharacterInfo character = GetCharacterByGUID(item);
			if (character == null)
			{
				continue;
			}
			CardExcel cardExcel = GameData.CardData.Values.FirstOrDefault((CardExcel x) => GameResourceTemplateId.FromGdpl(x.Genre, x.Detail, x.Particular, x.Level) == character.TemplateId);
			if (cardExcel == null)
			{
				continue;
			}
			ulong num = (ulong)(Math.Max(0, character.Exp) + amount);
			UpgradeExpExcel value2;
			while (character.Level < 80 && GameData.UpgradeExpData.TryGetValue((int)character.Level, out value2))
			{
				uint num2 = ((cardExcel.Color >= 5) ? value2.SSRCardNeedExp : value2.CardNeedExp);
				if (num2 == 0 || num < num2)
				{
					break;
				}
				num -= num2;
				character.Level++;
			}
			character.Exp = (int)Math.Min(2147483647uL, num);
			sync.Items.Add(character.ToProto());
		}
	}

	public int AddExperienceToAllLineups(uint amount, NtfSyncPlayer sync)
	{
		if (amount == 0)
		{
			return 0;
		}
		HashSet<uint> hashSet = new HashSet<uint>();
		foreach (LineupDataInfo value2 in Player.LineupManager.LineupData.LineupInfo.Values)
		{
			if (value2.Member1 != 0)
			{
				hashSet.Add(value2.Member1);
			}
			if (value2.Member2 != 0)
			{
				hashSet.Add(value2.Member2);
			}
			if (value2.Member3 != 0)
			{
				hashSet.Add(value2.Member3);
			}
		}
		int num = 0;
		foreach (uint item in hashSet)
		{
			CharacterInfo characterByGUID = GetCharacterByGUID(item);
			if (characterByGUID != null && characterByGUID.Level < 80)
			{
				int num2 = characterByGUID.Exp + (int)amount;
				UpgradeExpExcel value;
				while (characterByGUID.Level < 80 && GameData.UpgradeExpData.TryGetValue((int)characterByGUID.Level, out value) && value.CardNeedExp != 0 && num2 >= value.CardNeedExp)
				{
					num2 -= (int)value.CardNeedExp;
					characterByGUID.Level++;
					num++;
				}
				characterByGUID.Exp = num2;
				sync.Items.Add(characterByGUID.ToProto());
			}
		}
		return num;
	}

	public async ValueTask RepairCharacterWeapons()
	{
		bool changed = false;
		// 第 627 节：先把「一把武器挂在多个角色身上」的存档拆开。老版本 Weapon_Replace
		// 只写自己那张卡，没管新武器原来归谁，于是两个人指向同一条 WeaponUniqueId，
		// 界面上就成了「一把枪两人共用」。这里以武器自带的 EquipAvatarId 为准留一个主人，
		// 其余角色卸下；下面第一段循环会顺手给他们补回默认武器（幂等）。
		Dictionary<uint, GameWeaponInfo> weaponById = new Dictionary<uint, GameWeaponInfo>();
		Dictionary<uint, List<CharacterInfo>> holders = new Dictionary<uint, List<CharacterInfo>>();
		foreach (CharacterInfo character in CharacterData.Characters)
		{
			if (character.WeaponUniqueId == 0)
			{
				continue;
			}
			if (!weaponById.TryGetValue(character.WeaponUniqueId, out GameWeaponInfo weapon))
			{
				weapon = Player.InventoryManager.GetWeaponItem(character.WeaponUniqueId);
				if (weapon == null)
				{
					continue;
				}
				weaponById[character.WeaponUniqueId] = weapon;
			}
			if (!holders.TryGetValue(weapon.UniqueId, out List<CharacterInfo> list))
			{
				list = new List<CharacterInfo>();
				holders[weapon.UniqueId] = list;
			}
			list.Add(character);
		}
		foreach (KeyValuePair<uint, List<CharacterInfo>> pair in holders)
		{
			if (pair.Value.Count <= 1)
			{
				continue;
			}
			GameWeaponInfo shared = weaponById[pair.Key];
			CharacterInfo keeper = pair.Value.Find((CharacterInfo c) => c.Guid == shared.EquipAvatarId) ?? pair.Value[0];
			foreach (CharacterInfo holder in pair.Value)
			{
				if (holder.Guid == keeper.Guid)
				{
					continue;
				}
				holder.WeaponUniqueId = 0u;
				changed = true;
				Logger.GetByClassName().Warn($"Weapon {pair.Key} was equipped on cards {keeper.Guid} and {holder.Guid} at once; released from card {holder.Guid} (uid={Player.Uid}).");
			}
		}
		HashSet<uint> equippedWeaponIds = new HashSet<uint>();
		foreach (CharacterInfo character in CharacterData.Characters)
		{
			GameWeaponInfo weapon = Player.InventoryManager.GetWeaponItem(character.WeaponUniqueId);
			if (weapon == null)
			{
				CardExcel cardData = GameData.CardData.Values.FirstOrDefault((CardExcel x) => GameResourceTemplateId.FromGdpl(x.Genre, x.Detail, x.Particular, x.Level) == character.TemplateId);
				if (cardData != null && cardData.DefaultWeaponGPDL.Count >= 4)
				{
					weapon = await Player.InventoryManager.AddWeaponItem((ItemTypeEnum)cardData.DefaultWeaponGPDL[0], cardData.DefaultWeaponGPDL[1], cardData.DefaultWeaponGPDL[2], cardData.DefaultWeaponGPDL[3], 1u, sendPacket: false);
					if (weapon != null)
					{
						character.WeaponUniqueId = weapon.UniqueId;
						changed = true;
					}
				}
			}
			if (weapon != null)
			{
				if (weapon.EquipAvatarId != character.Guid)
				{
					weapon.EquipAvatarId = character.Guid;
					changed = true;
				}
				equippedWeaponIds.Add(weapon.UniqueId);
			}
		}
		foreach (GameWeaponInfo weapon2 in Player.InventoryManager.InventoryData.Weapons.Values)
		{
			if (!equippedWeaponIds.Contains(weapon2.UniqueId) && weapon2.EquipAvatarId != 0)
			{
				weapon2.EquipAvatarId = 0u;
				changed = true;
			}
		}
		// 第 639 节：装备状态还要落到 Item.Flag 的 FLAG_USE 位。客户端 Weapon.CanUse() 只认
		// 「非 LOCK 且非 USE」，强化材料列表（Weapon.GetAllCanConsumeWeapon）就是按它过滤的。
		// 过去只写 EquipAvatarId，已装备的武器在材料列表里看起来仍可点，选完被服务端拒绝，
		// 表现成「部分绿色武器无法当材料使用」。这里每次登录对齐一次，老存档自动修好。
		if (WeaponEquipFlag.SyncAll(Player.InventoryManager.InventoryData, equippedWeaponIds).Count > 0)
		{
			changed = true;
		}
		if (changed)
		{
			DatabaseHelper.SaveDatabaseType(CharacterData);
			DatabaseHelper.SaveDatabaseType(Player.InventoryManager.InventoryData);
		}
	}
}
