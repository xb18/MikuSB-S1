using System.Text.Json;
using System.Threading.Tasks;
using MikuSB.Database.Inventory;
using MikuSB.Enums.Item;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;

namespace MikuSB.GameServer.Server.CallGS.Handlers.Girl;

[CallGSApi("Weapon_ShowDefaultPart")]
public class Weapon_ShowDefaultPart : ICallGSHandler
{
	public async Task Handle(Connection connection, string param, ushort seqNo)
	{
		WeaponShowDefaultPartParam req = JsonSerializer.Deserialize<WeaponShowDefaultPartParam>(param);
		if (req == null)
		{
			await CallGSRouter.SendScript(connection, "Weapon_ShowDefaultPart", "{\"sErr\":\"error.BadParam\"}");
			return;
		}
		PlayerInstance player = connection.Player;
		GameWeaponInfo weaponData = player.InventoryManager.GetWeaponItem(req.Id);
		if (weaponData == null)
		{
			await CallGSRouter.SendScript(connection, "Weapon_ShowDefaultPart", "{}");
			return;
		}
		// Flag 是位掩码：只翻 FLAG_WEAPON_DEFAULT(16) 这一位。
		// 原来整体赋值会把 FLAG_LOCK(2)、FLAG_READED(4)、FLAG_WEAPON_AUDIO(32) 一起抹掉
		// （玩家锁定的武器设一次默认件就解锁了），与第 615/616 节同类问题。
		int flags = (int)weaponData.Flag;
		flags = (req.Flag == 1)
			? (flags | (int)ItemFlagEnum.FLAG_WEAPON_DEFAULT)
			: (flags & ~(int)ItemFlagEnum.FLAG_WEAPON_DEFAULT);
		weaponData.Flag = (ItemFlagEnum)flags;
		NtfSyncPlayer sync = new NtfSyncPlayer
		{
			Items = { weaponData.ToProto() }
		};
		await CallGSRouter.SendScript(connection, "Weapon_ShowDefaultPart", "null", sync);
	}
}
