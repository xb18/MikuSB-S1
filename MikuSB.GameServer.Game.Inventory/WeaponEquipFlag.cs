using System.Collections.Generic;
using System.Linq;
using MikuSB.Database.Inventory;
using MikuSB.Enums.Item;
using MikuSB.Proto;

namespace MikuSB.GameServer.Game.Inventory;

/// <summary>
/// 把「这把武器是不是正装备在某张卡上」写进 <c>Item.Flag</c> 的 <c>FLAG_USE</c>（=1）位。
///
/// 客户端判断一把武器能不能当强化材料，唯一依据是（619 与本次实测的字节码）：
/// <code>
/// Weapon.CanUse(item) = not item:HasFlag(Item.FLAG_LOCK)
///                   and not item:HasFlag(Item.FLAG_USE)
/// Weapon.GetAllCanConsumeWeapon()  -- 背包里全部武器按上面这条过滤
/// </code>
/// 服务端过去只维护 <c>EquipAvatarId</c>，从来不写 FLAG_USE，于是已装备的武器在客户端
/// 看起来「可以当材料」，玩家点选提交后服务端又按 EquipAvatarId 拒绝（tip.material_not_enough），
/// 表现就是「部分绿色武器无法当材料使用」（第 639 节）。
///
/// 这里只动 FLAG_USE 一位，用位运算，不覆盖 FLAG_LOCK / FLAG_READED / FLAG_WEAPON_AUDIO。
/// </summary>
public static class WeaponEquipFlag
{
	/// 角色卡上挂着的武器 uid（比 EquipAvatarId 更权威，能兜住历史脏数据）。
	public static HashSet<uint> CollectEquippedWeaponIds(IEnumerable<uint> cardWeaponIds)
	{
		HashSet<uint> hashSet = new HashSet<uint>();
		foreach (uint id in cardWeaponIds)
		{
			if (id != 0)
			{
				hashSet.Add(id);
			}
		}
		return hashSet;
	}

	/// 同步单把；返回是否真的改了。
	public static bool Sync(GameWeaponInfo weapon, HashSet<uint>? equippedWeaponIds = null)
	{
		bool equipped = weapon.EquipAvatarId != 0 || (equippedWeaponIds != null && equippedWeaponIds.Contains(weapon.UniqueId));
		ItemFlagEnum want = (equipped ? (weapon.Flag | ItemFlagEnum.FLAG_USE) : (weapon.Flag & ~ItemFlagEnum.FLAG_USE));
		if (want == weapon.Flag)
		{
			return false;
		}
		weapon.Flag = want;
		return true;
	}

	/// 全量对齐；返回被改动的武器（调用方负责落库 + 下发）。
	public static List<GameWeaponInfo> SyncAll(InventoryData inventory, HashSet<uint>? equippedWeaponIds = null)
	{
		List<GameWeaponInfo> changed = new List<GameWeaponInfo>();
		foreach (GameWeaponInfo weapon in inventory.Weapons.Values)
		{
			if (Sync(weapon, equippedWeaponIds))
			{
				changed.Add(weapon);
			}
		}
		return changed;
	}
}
