using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using MikuSB.Database.Inventory;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;

namespace MikuSB.GameServer.Game.Support;

public static class SupportRikiService
{
	/// <summary>后勤图鉴属性：Gid 41 / Sid 1，值是 {“Genre-Detail-Particular”: 最高等级} 的 JSON。</summary>
	private const uint RikiGid = 41u;

	private const uint RikiSid = 1u;

	public static void Sync(PlayerInstance player, NtfSyncPlayer? sync = null)
	{
		Dictionary<string, uint> dictionary = new Dictionary<string, uint>();
		foreach (GameSupportCardInfo value3 in player.InventoryManager.InventoryData.SupportCards.Values)
		{
			uint num = (uint)(value3.TemplateId & 0xFFFF);
			uint num2 = (uint)((value3.TemplateId >> 16) & 0xFFFF);
			uint num3 = (uint)((value3.TemplateId >> 32) & 0xFFFF);
			if (num != 0 && num2 != 0 && num3 != 0)
			{
				string key = $"{num}-{num2}-{num3}";
				if (!dictionary.TryGetValue(key, out var value) || value3.Level > value)
				{
					dictionary[key] = value3.Level;
				}
			}
		}
		// 第 618 节：图鉴只增不减。原来每次 Sync 都用「现在背包里还剩哪些卡」重算，
		// 于是清满级后勤（logiclean）、把卡当狗粮喂掉、分解之后，图鉴等级会跟着往下掉，
		// 玩家看到的是「图鉴掉级」。图鉴本质是收集记录，改成与已有属性合并取最大值：
		// 只有刷新到更高的等级才覆盖，删卡不再回退。
		string? old = player.Data.StrAttrs.FirstOrDefault((x) => x.Gid == RikiGid && x.Sid == RikiSid)?.Val;
		if (!string.IsNullOrEmpty(old))
		{
			try
			{
				Dictionary<string, uint>? history = JsonSerializer.Deserialize<Dictionary<string, uint>>(old);
				if (history != null)
				{
					foreach (KeyValuePair<string, uint> pair in history)
					{
						if (!dictionary.TryGetValue(pair.Key, out var current) || pair.Value > current)
						{
							dictionary[pair.Key] = pair.Value;
						}
					}
				}
			}
			catch (JsonException)
			{
				// 旧值不是合法 JSON 就当没有，按现有卡重算。
			}
		}
		string value2 = JsonSerializer.Serialize(dictionary);
		player.SetStrAttr(RikiGid, RikiSid, value2);
		if (sync != null)
		{
			sync.CustomStr[player.ToShiftedAttrKey(RikiGid, RikiSid)] = value2;
			sync.CustomStr[player.ToPackedAttrKey(RikiGid, RikiSid)] = value2;
		}
	}
}

