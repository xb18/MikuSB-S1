using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MikuSB.Data;
using MikuSB.Data.Excel;
using MikuSB.Database.Inventory;
using MikuSB.GameServer.Game.Player;
using MikuSB.GameServer.Server.Packet.Send.Misc;
using MikuSB.Proto;
using MikuSB.Util;

namespace MikuSB.GameServer.Server.CallGS.Handlers.Shop;

[CallGSApi("ShopLogic_ConvertGirlPieces")]
public class ShopLogic_ConvertGirlPieces : CallGSHandler
{
	private readonly record struct PieceRequest(uint[] PieceGdpl, uint Count);

	private static readonly Logger Log = new Logger("ShopLogic_ConvertGirlPieces");

	private const uint SuppliesGenre = 5u;

	private const uint PieceDetail = 4u;

	/// <summary>分解产物大类：5-19-x-x。</summary>
	private const uint CutDetail = 19u;

	/// <summary>分解产物的 Particular 段恒为 1，档位在 Level 段。</summary>
	private const uint CutParticular = 1u;

	/// <summary>颜色档位 → 产物 Level：1 = 原初思念片段（紫），2 = 新选思念片段（橙）。</summary>
	private const uint CutLevelLow = 1u;

	private const uint CutLevelHigh = 2u;

	/// <summary>每 1 个提取物分解出 10 个思念片段。</summary>
	private const uint CutPerPiece = 10u;

	private const uint MaxPieceCount = 999999u;

	private const int MaxEntries = 200;

	protected override async Task<CallGSResult> HandleAsync(CallGSContext context, string param)
	{
		PlayerInstance player = context.Connection.Player;
		JsonArray body;
		try
		{
			body = (string.IsNullOrWhiteSpace(param) ? null : (JsonNode.Parse(param) as JsonArray));
		}
		catch (JsonException)
		{
			body = null;
		}
		if (body == null || body.Count == 0 || body.Count > 200)
		{
			return Reject(player, $"body is not a usable array of {200} entries or fewer ({param.Length} chars: {Truncate(param)})");
		}
		List<PieceRequest> requests = new List<PieceRequest>(body.Count);
		Dictionary<ulong, uint> wantedPieces = new Dictionary<ulong, uint>();
		Dictionary<uint, uint> awardTotals = new Dictionary<uint, uint>();
		List<uint> awardOrder = new List<uint>();
		uint value;
		foreach (JsonNode node in body)
		{
			if (!(node is JsonObject entry))
			{
				return Reject(player, "element is not an object");
			}
			uint[] pieceGdpl = ReadGdpl(entry["sPieceGDPLN"], 5);
			uint[] girlGdpl = ReadGdpl(entry["sGirlGDPL"], 4);
			if (pieceGdpl == null || girlGdpl == null)
			{
				return Reject(player, "element has no usable sGirlGDPL/sPieceGDPLN");
			}
			if (pieceGdpl[0] != 5 || pieceGdpl[1] != 4)
			{
				return Reject(player, "piece " + Describe(pieceGdpl) + " is not a character piece");
			}
			if (girlGdpl[0] != 1)
			{
				return Reject(player, "card " + Describe(girlGdpl) + " is not a girl card");
			}
			CardExcel cardConfig = GameData.CardData.Values.FirstOrDefault((CardExcel x) => (ulong)x.Genre == (ulong)girlGdpl[0] && x.Detail == girlGdpl[1] && x.Particular == girlGdpl[2] && x.Level == girlGdpl[3]);
			if (cardConfig == null)
			{
				return Reject(player, "card " + Describe(girlGdpl) + " has no template");
			}
			if (!IsPieceOfCard(cardConfig, pieceGdpl, girlGdpl))
			{
				return Reject(player, "piece " + Describe(pieceGdpl) + " does not belong to card " + Describe(girlGdpl));
			}
			uint count = pieceGdpl[4];
			if (count == 0 || count > 999999)
			{
				return Reject(player, $"piece count {count} is out of range");
			}
			ulong pieceTemplate = GameResourceTemplateId.FromGdpl(pieceGdpl[0], pieceGdpl[1], pieceGdpl[2], pieceGdpl[3]);
			if (!GameData.SuppliesByFullId.TryGetValue(pieceTemplate, out SuppliesExcel piece))
			{
				return Reject(player, "piece " + Describe(pieceGdpl) + " has no supply template");
			}
			int color = piece.Color;
			if (1 == 0)
			{
			}
			switch (color)
			{
			case 3:
			case 4:
				value = CutLevelLow;
				break;
			case 5:
				value = CutLevelHigh;
				break;
			default:
				value = 0u;
				break;
			}
			if (1 == 0)
			{
			}
			// 分解产物是 5-19-1-档位：Detail=19、Particular 固定 1，颜色档位落在 Level 上。
			// 配置里只有 5-19-1-1（原初思念片段，紫）和 5-19-1-2（新选思念片段，橙），
			// 早期代码把档位写进了 Particular，拼出 5-19-2-1 这种不存在的号，所以必然被拒。
			uint cutLevel = value;
			if (cutLevel == 0)
			{
				return Reject(player, $"piece {Describe(pieceGdpl)} has unconvertible color {piece.Color}");
			}
			if (!GameData.SuppliesByFullId.ContainsKey(GameResourceTemplateId.FromGdpl(SuppliesGenre, CutDetail, CutParticular, cutLevel)))
			{
				return Reject(player, $"converted supply {SuppliesGenre}-{CutDetail}-{CutParticular}-{cutLevel} has no template");
			}
			requests.Add(new PieceRequest(pieceGdpl, count));
			wantedPieces[pieceTemplate] = wantedPieces.GetValueOrDefault(pieceTemplate) + count;
			if (!awardTotals.ContainsKey(cutLevel))
			{
				awardOrder.Add(cutLevel);
			}
			awardTotals[cutLevel] = awardTotals.GetValueOrDefault(cutLevel) + count * CutPerPiece;
			piece = null;
		}
		List<BaseGameItemInfo> wallets = new List<BaseGameItemInfo>(wantedPieces.Count);
		foreach (KeyValuePair<ulong, uint> item in wantedPieces)
		{
			item.Deconstruct(out var key, out value);
			ulong pieceTemplate2 = key;
			uint wanted = value;
			BaseGameItemInfo wallet = player.InventoryManager.InventoryData.Items.Values.FirstOrDefault((BaseGameItemInfo x) => x.TemplateId == pieceTemplate2);
			if (wallet == null || wallet.ItemCount < wanted)
			{
				Log.Info($"Conversion refused, uid={player.Uid}: wants {wanted}x template {pieceTemplate2}, owns {wallet?.ItemCount ?? 0}");
				return CallGSResult.Error("tip.NotEnoughItem");
			}
			wallets.Add(wallet);
		}
		foreach (PieceRequest request in requests)
		{
			if (!PortCurrency.TrySpendItem(player, request.PieceGdpl, request.Count, out string spendError))
			{
				Log.Warn($"Charge failed after the affordability pass, uid={player.Uid} {request.Count}x {Describe(request.PieceGdpl)}: {spendError}");
				return CallGSResult.Error(spendError);
			}
			spendError = null;
		}
		await player.SendPacket(new PacketNtfCallScript(wallets));
		List<uint[]> rewardRows = new List<uint[]>(awardOrder.Count);
		foreach (uint cutLevel2 in awardOrder)
		{
			rewardRows.Add(new uint[5]
			{
				SuppliesGenre,
				CutDetail,
				CutParticular,
				cutLevel2,
				awardTotals[cutLevel2]
			});
		}
		NtfSyncPlayer sync = new NtfSyncPlayer();
		JsonArray award = await player.RewardManager.GrantConfiguredRewardsAsync(rewardRows, sync);
		PortCurrency.Persist(player);
		uint spentPieces = wantedPieces.Values.Aggregate(0u, (uint total, uint num) => total + num);
		Log.Info($"Conversion, uid={player.Uid}: {spentPieces} piece(s) into {string.Join(" + ", rewardRows.Select(Describe))}");
		// 不指定 api：CallGSHandler 会回落到请求名 ShopLogic_ConvertGirlPieces，
		// 与其他处理器一致。原来硬写 Item_ConvertGirlPieces 是猜的，客户端并不等这个名字。
		return CallGSResult.Ok(new JsonObject { ["tbAward"] = award }, sync);
	}

	private static CallGSResult Reject(PlayerInstance player, string reason)
	{
		Log.Warn($"Rejected ShopLogic_ConvertGirlPieces request, uid={player.Uid}: {reason}");
		return CallGSResult.Error("error.BadParam");
	}

	/// <summary>
	/// 判断这份提取物是否属于该角色卡。
	/// 权威依据是角色卡模板自己的 Pieces 字段（card.girl143 → [[5,4,14,3,30]]），
	/// 而不是把两者的 GDPL 按位对齐：提取物是 5-4-14-3，角色卡是 1-14-3-1，
	/// 只有「提取物.Particular == 卡.Detail」「提取物.Level == 卡.Particular」这种错位对应，
	/// 早期代码却拿固定的 Detail=4 去比卡片的 Detail，等于恒不成立，所以点击分解必然被拒。
	/// </summary>
	private static bool IsPieceOfCard(CardExcel card, uint[] pieceGdpl, uint[] girlGdpl)
	{
		if (card.Pieces != null && card.Pieces.Count > 0)
		{
			foreach (List<int> row in card.Pieces)
			{
				if (row != null && row.Count >= 4 && row[0] == pieceGdpl[0] && row[1] == pieceGdpl[1] && row[2] == pieceGdpl[2] && row[3] == pieceGdpl[3])
				{
					return true;
				}
			}
			return false;
		}
		return pieceGdpl[2] == girlGdpl[1] && pieceGdpl[3] == girlGdpl[2];
	}

	private static uint[]? ReadGdpl(JsonNode? node, int parts)
	{
		try
		{
			if (!(node is JsonValue jsonValue) || !jsonValue.TryGetValue<string>(out string value) || string.IsNullOrWhiteSpace(value))
			{
				return null;
			}
			string[] array = value.Split('-');
			if (array.Length != parts)
			{
				return null;
			}
			uint[] array2 = new uint[parts];
			for (int i = 0; i < parts; i++)
			{
				if (!uint.TryParse(array[i].Trim(), out array2[i]))
				{
					return null;
				}
			}
			return array2;
		}
		catch
		{
			return null;
		}
	}

	private static string Describe(uint[] gdpl)
	{
		return string.Join('-', gdpl);
	}

	private static string Truncate(string text)
	{
		return (text.Length <= 200) ? text : (text.Substring(0, 200) + "...");
	}
}
