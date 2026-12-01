using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using MikuSB.Data;
using MikuSB.Data.Excel;
using MikuSB.Database;
using MikuSB.Database.Inventory;
using MikuSB.GameServer.Game.Player;
using MikuSB.GameServer.Game.Support;

namespace S1Admin;

/// <summary>
/// GM 后台「后勤发放（整套小队）」。
///
/// 用途：后勤刷词条太看脸。这里直接按**小队**发一套（3 件）后勤给玩家，
/// 三件全部满级、三条词条直写成指定的最高档，不用消耗重修材料、也不用进游戏点确认。
///
/// 小队口径：
///   · 一个小队 = 一个 SuitSkillID，正好 3 张卡（Detail 1/2/3，对应情报 / 医疗 / 防务几类）。
///   · 名字分两层：suit_skill.json 的 TwoSkillID 是技能 ID，
///     language/skill_describe.json 里的 "{技能ID}_name" 才是「达摩」「底比斯」这类小队名。
///   · 少数小队（17 个）除了 Level 1 还有 Level 2 的「专精版」，词条池是固定的双词条
///     （如攻击力 + 同调指数），所以列表里同一个名字会出现两条，带「（专精）」后缀。
///   · 列表按稀有度（support_card.json 的 Color）分段：
///     专属套（五星、有推荐角色）→ 通用套（有用途标签的）→ 老四星套 → 三星套。
///     专精版（Level 2）整段不列，见 ShowSpecialized。
///     四星 / 三星不参与推荐搭配，所以一律不带角色名，并且排在列表最下面。
///
/// 词条口径（与客户端后勤界面一致）：
///   · 词条存在 GameSupportCardInfo.Affixs 里，两个 uint 一组 = (AffixId, Tier)，
///     逻辑槽 1/2 是基础词条、3 是专攻词条，4/5 是「待选位」（重修后等玩家确认的那一格），
///     这里只写 1/2/3，4/5 清空，避免客户端弹「新词条待确认」。
///   · 候选词条由卡模板的 AffixPool 决定：AffixPool[0] / [1] 是两条基础词条的池，
///     AffixPool[2] 是专攻池（低品质卡只有两个元素，就没有专攻槽）。
///   · 池 → 词条 ID 的映射来自 Resources/item/support/affix_pool.json：
///       池 1/2/3  → 基础 9 项，ID 1~9 / 10~18 / 19~27（数值三档递进）
///       池 4/5/6  → 专攻 8 项，ID 28~35 / 36~43 / 44~51
///       池 7~12   → 双词条固定池，ID 见 SpecialPools（55~62，没有档位）
///   · 每个 ID 的档位数取自 GameData.SupportAffixData[affixId].TierCount，
///     「最高值」就是把 Tier 设成这个档位数（一般 5，固定词条 1）。
/// </summary>
public static class SupportAffixGm
{
	/// <summary>基础词条：顺序与客户端后勤界面九宫格一致（爆发能量 / 暴伤 / 同调 / 生命 / 攻击 / 防御 / 射击暴击 / 技能急速 / 常规能量）。</summary>
	private static readonly (string Key, string Name)[] BaseWords =
	{
		("CharacterEnergyEfficiency", "爆发能量获取率"),
		("CriticalDamageAddtion", "暴击伤害增幅"),
		("SkillMastery", "同调指数"),
		("HealthPer", "最大生命"),
		("AttackPer", "攻击力"),
		("DefencePer", "防御力"),
		("CriticalValue", "射击暴击率"),
		("SkillCDQuick", "技能急速"),
		("NormalEnergySpeedPer", "常规能量回复速度")
	};

	/// <summary>专攻词条：池 4/5/6 的八项，顺序与 affix.json 的 ID 顺序一致。</summary>
	private static readonly (string Key, string Name)[] SpecialtyWords =
	{
		("HealBonus", "治疗加成"),
		("ShieldDynamicAddtion", "护盾强度"),
		("Command", "附属单位强度"),
		("FireDamageBonus", "高热类型伤害"),
		("ThunderDamageBonus", "电击类型伤害"),
		("IceDamageBonus", "低温类型伤害"),
		("SuperpowersDamageBonus", "特异类型伤害"),
		("EntityBulletDamageBonus", "动能类型伤害")
	};

	/// <summary>池 7~12：双词条固定池（专精后勤，数值写死，只有一档）。</summary>
	private static readonly Dictionary<int, int[]> SpecialPools = new Dictionary<int, int[]>
	{
		[7] = new[] { 55, 56 },
		[8] = new[] { 57, 58 },
		[9] = new[] { 59, 60 },
		[10] = new[] { 61, 60 },
		[11] = new[] { 62, 60 },
		[12] = new[] { 59, 62 }
	};

	/// <summary>固定词条 ID → 显示名（对应 affix.json 里的属性名）。</summary>
	private static readonly Dictionary<int, string> FixedNames = new Dictionary<int, string>
	{
		[55] = "攻击力",
		[56] = "同调指数",
		[57] = "攻击力",
		[58] = "同调指数",
		[59] = "攻击力",
		[60] = "同调指数",
		[61] = "防御力",
		[62] = "最大生命"
	};

	/// <summary>
	/// 手工标注的小队用途，显示在名字后面的括号里。有标签的套不再列角色名
	/// （通用辅助套能配很多人，列出来只会把下拉框拉得很宽、反而看不出重点）。
	/// 编号来自 support_card.json 的 SuitSkillID。
	/// </summary>
	private static readonly Dictionary<int, string> SuitTags = new Dictionary<int, string>
	{
		[10017] = "射击输出",    // 达摩
		[10018] = "技能输出",    // 底比斯
		[10019] = "爆发技输出",  // 芬尼亚
		[10020] = "附属治疗",    // 摩伊拉
		[10021] = "附属输出",    // 梵星
		[10022] = "护盾增效",    // 凯夫曼
		[10023] = "增伤辅助",    // 领航者
		[10024] = "射击输出",    // 天岩户
		[10025] = "抗性削弱",    // 曙光
		[10026] = "射击输出",    // 水穗
		[10027] = "爆发能量"     // 新叶
	};

	/// <summary>
	/// 是否列「专精版」（Level 2）后勤套。
	/// 2026-11-30 用户要求专精套整段删掉，列表只留普通版；改回 true 即可恢复
	/// （原本 17 套有专精版）。注意发放也走同一份列表，关掉后就发不出专精版。
	/// </summary>
	private const bool ShowSpecialized = false;

	/// <summary>一个小队的一个品质版本（Level 1 普通 / Level 2 专精）。</summary>
	private sealed class SuitInfo
	{
		public int Id;
		public string Name;
		public int Level;
		public int Particular;
		public List<SupportCardExcel> Cards;

		/// <summary>稀有度（support_card.json 的 Color：3 星 / 4 星 / 5 星）。</summary>
		public int Rarity;

		/// <summary>手工标注的用途标签（增伤辅助 / 射击输出 / 抗性削弱 等），有标签就不再列角色名。</summary>
		public string Tag;

		/// <summary>适配角色名（来自 Recommend.json 的推荐后勤反查，可能为空）。只有五星套才填。</summary>
		public List<string> Characters;

		/// <summary>
		/// 列表分组：0 = 专属套（五星、有推荐角色），1 = 通用套（有用途标签的），
		/// 2 = 老四星套，3 = 三星套。
		/// 专属套排最前，通用套紧随其后；四星 / 三星不参与推荐搭配、也没有「适配角色」，
		/// 所以单独隔开、一律不带角色名，并且排在列表最下面（三星比四星更靠后）。
		/// </summary>
		public int Group
		{
			get
			{
				if (Rarity >= 5)
				{
					return string.IsNullOrEmpty(Tag) ? 0 : 1;
				}
				return (Rarity == 4) ? 2 : 3;
			}
		}

		public string Label
		{
			get
			{
				string text = (Level >= 2) ? (Name + " · 专精") : Name;
				// 有手工标签的套（通用辅助套、领航者这种没有单一适配角色的）直接显示标签，
				// 专精版也一样带，例如「底比斯 · 专精（技能输出）」。
				if (!string.IsNullOrEmpty(Tag))
				{
					return text + "（" + Tag + "）";
				}
				if (Characters == null || Characters.Count == 0)
				{
					return text;
				}
				// 只显示前两个，人多的（阿玛纳这种通用套）用「等 N 人」收尾，免得下拉框太宽。
				string list = (Characters.Count <= 2)
					? string.Join(" / ", Characters)
					: (Characters[0] + " / " + Characters[1] + " 等" + Characters.Count + "人");
				return text + "（" + list + "）";
			}
		}
	}

	private sealed class LangTables
	{
		public Dictionary<string, string> Girls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		public Dictionary<string, string> Supports = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		public Dictionary<string, string> CardI18n = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
	}

	private static LangTables _lang;
	private static List<SuitInfo> _suits;
	private static string _suitError;

	private static LangTables Lang
	{
		get
		{
			if (_lang != null)
			{
				return _lang;
			}
			LangTables langTables = new LangTables();
			try
			{
				langTables.Girls = LoadLang("card.json");
				langTables.Supports = LoadLang("support.json");
				langTables.CardI18n = LoadCardI18n();
			}
			catch
			{
			}
			_lang = langTables;
			return _lang;
		}
	}

	/// <summary>
	/// 依次在「当前目录 / 程序目录 / 程序目录往上几层」找 Resources 下的文件。
	/// 服务端被 `一键启动.cmd` 拉起时当前目录就是 S1，但直接跑 dll 时不是，所以多试几处。
	/// </summary>
	private static string FindResource(params string[] relative)
	{
		List<string> roots = new List<string>();
		try
		{
			roots.Add(Directory.GetCurrentDirectory());
		}
		catch
		{
		}
		try
		{
			roots.Add(AppContext.BaseDirectory);
			DirectoryInfo dir = new DirectoryInfo(AppContext.BaseDirectory);
			for (int i = 0; i < 4 && dir?.Parent != null; i++)
			{
				dir = dir.Parent;
				roots.Add(dir.FullName);
			}
		}
		catch
		{
		}
		foreach (string root in roots)
		{
			if (string.IsNullOrEmpty(root))
			{
				continue;
			}
			string path = Path.Combine(new string[] { root }.Concat(relative).ToArray());
			if (File.Exists(path))
			{
				return path;
			}
		}
		return null;
	}

	private static JsonDocument ReadJson(string path)
	{
		if (string.IsNullOrEmpty(path) || !File.Exists(path))
		{
			return null;
		}
		try
		{
			return JsonDocument.Parse(File.ReadAllText(path));
		}
		catch
		{
			return null;
		}
	}

	/// <summary>
	/// 后勤卡模板 → 名称 key：support_card.json 里每行是 {Genre, Detail, Particular, Level, I18n}，
	/// 用 "G-D-P-L" 做键；SupportCardExcel 上没有 I18n 字段（它是反编译出来的精简表），
	/// 所以名称只能从这里补。
	/// </summary>
	private static Dictionary<string, string> LoadCardI18n()
	{
		Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		using JsonDocument doc = ReadJson(FindResource("Resources", "item", "templates", "support_card.json"));
		if (doc == null)
		{
			return map;
		}
		foreach (JsonElement row in doc.RootElement.EnumerateArray())
		{
			string i18n = ReadString(row, "I18n");
			if (string.IsNullOrEmpty(i18n))
			{
				continue;
			}
			string key = $"{ReadInt(row, "Genre")}-{ReadInt(row, "Detail")}-{ReadInt(row, "Particular")}-{ReadInt(row, "Level")}";
			map[key] = i18n;
		}
		return map;
	}

	/// <summary>后勤卡模板 → SuitSkillID（也就是「哪一个小队」）。</summary>
	private static Dictionary<string, int> LoadCardSuitMap()
	{
		Dictionary<string, int> map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		using JsonDocument doc = ReadJson(FindResource("Resources", "item", "templates", "support_card.json"));
		if (doc == null)
		{
			return map;
		}
		foreach (JsonElement row in doc.RootElement.EnumerateArray())
		{
			int suitId = ReadInt(row, "SuitSkillID");
			if (suitId <= 0)
			{
				continue;
			}
			string key = $"{ReadInt(row, "Genre")}-{ReadInt(row, "Detail")}-{ReadInt(row, "Particular")}-{ReadInt(row, "Level")}";
			map[key] = suitId;
		}
		return map;
	}

	/// <summary>
	/// SuitSkillID → 中文小队名。suit_skill.json 只给了 TwoSkillID，
	/// 名字在 language/skill_describe.json 的 "{TwoSkillID}_name" 上。
	/// </summary>
	private static Dictionary<int, string> LoadSuitNames()
	{
		Dictionary<int, string> names = new Dictionary<int, string>();
		Dictionary<int, string> skillNames = new Dictionary<int, string>();
		using (JsonDocument skillDoc = ReadJson(FindResource("Resources", "language", "skill_describe.json")))
		{
			if (skillDoc != null)
			{
				foreach (JsonElement row in skillDoc.RootElement.EnumerateArray())
				{
					string key = ReadString(row, "Key");
					string name = ReadString(row, "zh_CN");
					if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(name) || !key.EndsWith("_name", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					int skillId;
					if (int.TryParse(key.Substring(0, key.Length - 5), out skillId))
					{
						skillNames[skillId] = name;
					}
				}
			}
		}
		using JsonDocument suitDoc = ReadJson(FindResource("Resources", "item", "support", "suit_skill.json"));
		if (suitDoc == null)
		{
			return names;
		}
		foreach (JsonElement row in suitDoc.RootElement.EnumerateArray())
		{
			int suitId = ReadInt(row, "ID");
			if (suitId <= 0 || !row.TryGetProperty("TwoSkillID", out JsonElement twoNode) || twoNode.ValueKind != JsonValueKind.Array)
			{
				continue;
			}
			foreach (JsonElement skillIdNode in twoNode.EnumerateArray())
			{
				if (skillIdNode.TryGetInt32(out int skillId) && skillNames.TryGetValue(skillId, out string name))
				{
					names[suitId] = name;
					break;
				}
			}
		}
		return names;
	}

	private static int ReadInt(JsonElement row, string name)
	{
		if (!row.TryGetProperty(name, out JsonElement node))
		{
			return 0;
		}
		if (node.ValueKind == JsonValueKind.Number && node.TryGetInt32(out int number))
		{
			return number;
		}
		int parsed;
		return int.TryParse(node.ToString(), out parsed) ? parsed : 0;
	}

	/// <summary>
	/// 安全读字符串。语言表里有几行 zh_CN 是数字而不是文本
	/// （skill_describe.json 的 1215301_energy=12、1120101_CD=2.5 这类技能消耗/冷却占位），
	/// 直接 JsonElement.GetString() 会抛「requires an element of type 'String',
	/// but the target element has type 'Number'」，整张表就废了，所以这里按类型兜一下。
	/// </summary>
	private static string ReadString(JsonElement row, string name)
	{
		if (!row.TryGetProperty(name, out JsonElement node))
		{
			return null;
		}
		switch (node.ValueKind)
		{
		case JsonValueKind.String:
			return node.GetString();
		case JsonValueKind.Null:
		case JsonValueKind.Undefined:
			return null;
		default:
			return node.ToString();
		}
	}

	private static Dictionary<string, string> LoadLang(string file)
	{
		// Resources/language/<file> 是 [{ "Key": "girl011", "zh_CN": "安卡希雅" }] 这种扁平表。
		// 读不到就返回空表，界面退化成显示 ID，不影响功能。
		Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		using JsonDocument doc = ReadJson(FindResource("Resources", "language", file));
		if (doc == null)
		{
			return map;
		}
		foreach (JsonElement row in doc.RootElement.EnumerateArray())
		{
			string key = ReadString(row, "Key");
			string name = ReadString(row, "zh_CN");
			if (!string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(name))
			{
				map[key] = name;
			}
		}
		return map;
	}

	/// <summary>
	/// 小队 → 适配角色名。数据来自 Resources/item/Recommend.json：
	/// 里面每个角色一行，GDPL 是角色模板，Logistics1 / Logistics2 是两套推荐后勤
	/// （都是 GDPL 形式，Genre 固定 3）。把后勤 GDPL 换回 SuitSkillID，就得到
	/// 「这套后勤推荐给哪些角色」。
	/// 名字同样分两层：templates/card.json 的 I18n → language/card.json 的 zh_CN。
	/// 读不到就返回空表，界面只是不带角色名，不影响发放。
	/// </summary>
	private static Dictionary<int, List<string>> LoadSuitCharacters(LangTables lang, Dictionary<string, int> suitOf)
	{
		Dictionary<int, List<string>> map = new Dictionary<int, List<string>>();
		Dictionary<string, string> charI18n = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		using (JsonDocument cardDoc = ReadJson(FindResource("Resources", "item", "templates", "card.json")))
		{
			if (cardDoc != null)
			{
				foreach (JsonElement row in cardDoc.RootElement.EnumerateArray())
				{
					string i18n = ReadString(row, "I18n");
					if (!string.IsNullOrEmpty(i18n))
					{
						charI18n[GdplKey(row, "Genre", "Detail", "Particular", "Level")] = i18n;
					}
				}
			}
		}
		using JsonDocument recDoc = ReadJson(FindResource("Resources", "item", "Recommend.json"));
		if (recDoc == null)
		{
			return map;
		}
		foreach (JsonElement row in recDoc.RootElement.EnumerateArray())
		{
			if (!row.TryGetProperty("GDPL", out JsonElement gdpl) || gdpl.ValueKind != JsonValueKind.Array)
			{
				continue;
			}
			string i18n = charI18n.GetValueOrDefault(GdplKey(gdpl), "");
			if (string.IsNullOrEmpty(i18n))
			{
				continue;
			}
			string key = i18n.StartsWith("card.", StringComparison.OrdinalIgnoreCase) ? i18n.Substring(5) : i18n;
			// 显示成「少女名·装甲名」：同一个少女每个形态都有独立 title
			// （安卡希雅 → 辉夜 / 时之重奏，里芙 → 星期三 / 狂猎），只写装甲名认不出是谁。
			// 初版装甲的 title 是占位「[不予显示]」，这种以及缺失的情况只显示少女名。
			string girlName = lang.Girls.GetValueOrDefault(key, "");
			string armorName = lang.Girls.GetValueOrDefault(key + "_title", "");
			string charName = girlName;
			if (!string.IsNullOrEmpty(armorName) && !armorName.StartsWith("[", StringComparison.Ordinal))
			{
				charName = string.IsNullOrEmpty(girlName) ? armorName : (girlName + "·" + armorName);
			}
			if (string.IsNullOrEmpty(charName))
			{
				continue;
			}
			foreach (string field in new string[] { "Logistics1", "Logistics2" })
			{
				if (!row.TryGetProperty(field, out JsonElement listNode) || listNode.ValueKind != JsonValueKind.Array)
				{
					continue;
				}
				foreach (JsonElement part in listNode.EnumerateArray())
				{
					if (part.ValueKind != JsonValueKind.Array)
					{
						continue;
					}
					int suitId = suitOf.GetValueOrDefault(GdplKey(part), 0);
					if (suitId <= 0)
					{
						continue;
					}
					if (!map.TryGetValue(suitId, out List<string> list))
					{
						list = new List<string>();
						map[suitId] = list;
					}
					if (!list.Contains(charName))
					{
						list.Add(charName);
					}
				}
			}
		}
		return map;
	}

	/// <summary>把 JSON 里形如 [Genre, Detail, Particular, Level] 的数组拼成 "G-D-P-L" 键。</summary>
	private static string GdplKey(JsonElement array)
	{
		int[] num = new int[4];
		int i = 0;
		foreach (JsonElement item in array.EnumerateArray())
		{
			if (i >= 4)
			{
				break;
			}
			num[i++] = ((item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out int value)) ? value : 0);
		}
		return $"{num[0]}-{num[1]}-{num[2]}-{num[3]}";
	}

	/// <summary>同上，从行对象的四个字段拼键。</summary>
	private static string GdplKey(JsonElement row, string genre, string detail, string particular, string level)
	{
		return $"{ReadInt(row, genre)}-{ReadInt(row, detail)}-{ReadInt(row, particular)}-{ReadInt(row, level)}";
	}

	/// <summary>某张卡的中文名（读 support_card.json 的 I18n，再查 language/support.json）。</summary>
	private static string CardName(SupportCardExcel excel, LangTables lang)
	{
		if (excel == null)
		{
			return "";
		}
		string templateKey = $"{excel.Genre}-{excel.Detail}-{excel.Particular}-{excel.Level}";
		string i18n = lang.CardI18n.GetValueOrDefault(templateKey, "");
		if (string.IsNullOrEmpty(i18n))
		{
			return "";
		}
		string key = i18n.StartsWith("support.", StringComparison.OrdinalIgnoreCase) ? i18n.Substring(8) : i18n;
		return lang.Supports.GetValueOrDefault(key, i18n);
	}

	/// <summary>把全部后勤卡按（小队, 品质）分组，结果缓存一次。</summary>
	private static List<SuitInfo> AllSuits()
	{
		if (_suits != null)
		{
			return _suits;
		}
		List<SuitInfo> list = new List<SuitInfo>();
		try
		{
			LangTables lang = Lang;
			Dictionary<string, int> suitOf = LoadCardSuitMap();
			Dictionary<int, string> names = LoadSuitNames();
			Dictionary<int, List<string>> suitChars = LoadSuitCharacters(lang, suitOf);
			Dictionary<(int Suit, int Level), List<SupportCardExcel>> groups = new Dictionary<(int, int), List<SupportCardExcel>>();
			foreach (SupportCardExcel excel in GameData.SupportCardData)
			{
				string cardKey = $"{excel.Genre}-{excel.Detail}-{excel.Particular}-{excel.Level}";
				// 读不到小队表时按 Particular 兜底分组：同一次设计的三个部位 Particular 相同。
				int suitId = (suitOf.TryGetValue(cardKey, out int sid) ? sid : (1000 + (int)excel.Particular));
				// 专精版整段不列（见 ShowSpecialized）。
				if (excel.Level >= 2 && !ShowSpecialized)
				{
					continue;
				}
				(int, int) groupKey = (suitId, (int)excel.Level);
				if (!groups.TryGetValue(groupKey, out List<SupportCardExcel> cards))
				{
					cards = new List<SupportCardExcel>();
					groups[groupKey] = cards;
				}
				cards.Add(excel);
			}
			foreach (KeyValuePair<(int Suit, int Level), List<SupportCardExcel>> group in groups)
			{
				List<SupportCardExcel> cards = group.Value;
				cards.Sort((SupportCardExcel a, SupportCardExcel b) => a.Detail.CompareTo(b.Detail));
				int suitId = group.Key.Suit;
				string name = names.GetValueOrDefault(suitId, "");
				if (string.IsNullOrEmpty(name))
				{
					// 没读到名字就用第一张卡的名字凑一个，至少能认出来。
					string first = CardName(cards[0], lang);
					name = string.IsNullOrEmpty(first) ? ("小队 " + suitId) : (first + " 小队");
				}
				int rarity = (int)cards[0].Color;
				if (rarity <= 0)
				{
					// 表里没写 Color 时按五星处理，至少不会掉进「三星套」里。
					rarity = 5;
				}
				list.Add(new SuitInfo
				{
					Id = suitId,
					Name = name,
					Level = group.Key.Level,
					Particular = (int)cards[0].Particular,
					Cards = cards,
					Rarity = rarity,
					Tag = SuitTags.GetValueOrDefault(suitId),
					// 角色名只对五星套有意义：四星 / 三星本来就不在推荐表里做搭配。
					// 专精版（Level 2）和普通版共用同一份推荐角色，所以这里不按 Level 过滤。
					Characters = (rarity >= 5) ? suitChars.GetValueOrDefault(suitId) : null
				});
			}
			// 列表顺序：专属套 → 通用套 → 老四星套 → 三星套。
			// 四星 / 三星放最后是因为它们不参与推荐搭配，混在中间反而不好找。
			list.Sort(delegate(SuitInfo a, SuitInfo b)
			{
				int num = a.Group.CompareTo(b.Group);
				if (num != 0)
				{
					return num;
				}
				num = a.Id.CompareTo(b.Id);
				return (num != 0) ? num : a.Level.CompareTo(b.Level);
			});
		}
		catch (Exception ex)
		{
			// 出问题时把原因留下来，Describe 会把它带出去，省得只看到「0 条」不知道为啥。
			// 注意别把解析失败的半成品缓存下来，否则改完配置也得重启才能再试。
			_suitError = ex.GetType().Name + ": " + ex.Message;
			return list;
		}
		_suits = list;
		return _suits;
	}

	/// <summary>某个池里可选的词条（ID + 显示名），池未知时返回空表。</summary>
	private static List<(int Id, string Name)> OptionsFor(int poolId)
	{
		List<(int, string)> list = new List<(int, string)>();
		if (poolId >= 1 && poolId <= 3)
		{
			int num = (poolId - 1) * 9 + 1;
			for (int i = 0; i < BaseWords.Length; i++)
			{
				list.Add((num + i, BaseWords[i].Name));
			}
		}
		else if (poolId >= 4 && poolId <= 6)
		{
			int num2 = (poolId - 4) * 8 + 28;
			for (int j = 0; j < SpecialtyWords.Length; j++)
			{
				list.Add((num2 + j, SpecialtyWords[j].Name));
			}
		}
		else if (SpecialPools.TryGetValue(poolId, out int[] ids))
		{
			foreach (int id in ids)
			{
				list.Add((id, FixedNames.GetValueOrDefault(id, "词条 " + id)));
			}
		}
		return list;
	}

	/// <summary>该词条的最高档位（GameData 里没这行就按 5 档兜底）。</summary>
	private static uint MaxTier(int affixId)
	{
		int tierCount = GameData.SupportAffixData.GetValueOrDefault(affixId)?.TierCount ?? 5;
		return (uint)Math.Max(1, tierCount);
	}

	/// <summary>
	/// 列出全部可发放的小队（62 条：专属套 35 + 通用套 11 + 老四星 10 + 三星 6；专精版不列），
	/// 每条带上三件后勤的名字、三个词条位的候选表、以及玩家已有几件。
	/// </summary>
	public static JsonObject Describe(PlayerInstance player)
	{
		LangTables lang = Lang;
		HashSet<ulong> owned = new HashSet<ulong>();
		try
		{
			foreach (GameSupportCardInfo card in player.InventoryManager.InventoryData.SupportCards.Values)
			{
				owned.Add(card.TemplateId);
			}
		}
		catch
		{
		}
		JsonArray suits = new JsonArray();
		foreach (SuitInfo suit in AllSuits())
		{
			JsonArray parts = new JsonArray();
			foreach (SupportCardExcel card in suit.Cards)
			{
				string name = CardName(card, lang);
				parts.Add(string.IsNullOrEmpty(name) ? ("后勤 " + card.Detail) : name);
			}
			JsonArray options = new JsonArray();
			SupportCardExcel first = suit.Cards[0];
			int poolCount = first.AffixPool?.Count ?? 0;
			for (int i = 0; i < 3; i++)
			{
				JsonArray array = new JsonArray();
				if (i < poolCount)
				{
					foreach (var (id, name2) in OptionsFor(first.AffixPool[i]))
					{
						array.Add(new JsonObject
						{
							["id"] = (long)id,
							["name"] = name2,
							["maxTier"] = (long)MaxTier(id)
						});
					}
				}
				options.Add(array);
			}
			int have = suit.Cards.Count((SupportCardExcel x) => owned.Contains(x.TemplateId));
			JsonArray chars = new JsonArray();
			if (suit.Characters != null)
			{
				foreach (string charName in suit.Characters)
				{
					chars.Add(charName);
				}
			}
			suits.Add(new JsonObject
			{
				["id"] = (long)suit.Id,
				["level"] = (long)suit.Level,
				["key"] = $"{suit.Id}-{suit.Level}",
				["name"] = suit.Name,
				["label"] = suit.Label,
				["tag"] = suit.Tag ?? "",
				["particular"] = (long)suit.Particular,
				["rarity"] = (long)suit.Rarity,
				["group"] = (long)suit.Group,
				["parts"] = parts,
				["characters"] = chars,
				["options"] = options,
				["owned"] = (long)have
			});
		}
		JsonObject diag = new JsonObject
		{
			["error"] = _suitError ?? "",
			["cwd"] = Directory.GetCurrentDirectory(),
			["cardJson"] = FindResource("Resources", "item", "templates", "support_card.json") ?? "(not found)",
			["suitJson"] = FindResource("Resources", "item", "support", "suit_skill.json") ?? "(not found)",
			["skillJson"] = FindResource("Resources", "language", "skill_describe.json") ?? "(not found)",
			["suitOf"] = (long)LoadCardSuitMap().Count,
			["names"] = (long)LoadSuitNames().Count
		};
		try
		{
			diag["cardCount"] = (long)GameData.SupportCardData.Count;
		}
		catch (Exception ex)
		{
			diag["cardCount"] = ex.GetType().Name + ": " + ex.Message;
		}
		return new JsonObject
		{
			["ok"] = true,
			["uid"] = (long)player.Uid,
			["diag"] = diag,
			["suits"] = suits
		};
	}

	/// <summary>
	/// 发放一整套（3 件）该小队后勤，三件都满级，词条一/二/三按传入的 affixId 写最高档。
	/// 返回 { ok, message, count }；发出去的卡放在 granted 里，由调用方推给客户端。
	/// </summary>
	public static JsonObject Grant(PlayerInstance player, int suitId, int level, int affix1, int affix2, int affix3, out List<GameSupportCardInfo> granted)
	{
		granted = new List<GameSupportCardInfo>();
		if (suitId <= 0)
		{
			return Fail("请先选择一个小队");
		}
		if (affix1 <= 0)
		{
			return Fail("请先选择词条一");
		}
		if (affix2 <= 0)
		{
			return Fail("请先选择词条二");
		}
		if (affix1 == affix2)
		{
			return Fail("词条一和词条二不能选同一个");
		}
		int wantLevel = Math.Max(1, level);
		SuitInfo suit = AllSuits().FirstOrDefault((SuitInfo x) => x.Id == suitId && x.Level == wantLevel);
		if (suit == null)
		{
			suit = AllSuits().FirstOrDefault((SuitInfo x) => x.Id == suitId);
		}
		if (suit == null)
		{
			return Fail("找不到这个小队（可能是配置表没加载）");
		}
		int[] picks = new int[3] { affix1, affix2, affix3 };
		// 先整体校验一遍：只要有一件对不上就整单不发，避免只发出一半。
		foreach (SupportCardExcel card in suit.Cards)
		{
			if (card.MaxLevel <= 0)
			{
				return Fail("「" + CardName(card, Lang) + "」的等级上限为 0，配置表有问题");
			}
			int poolCount = card.AffixPool?.Count ?? 0;
			for (int i = 0; i < 3; i++)
			{
				if (picks[i] <= 0)
				{
					continue;
				}
				if (i >= poolCount)
				{
					return Fail(CardName(card, Lang) + " 没有第 " + (i + 1) + " 个词条位（这套后勤只有 " + poolCount + " 条词条）");
				}
				if (!OptionsFor(card.AffixPool[i]).Any(((int Id, string Name) o) => o.Id == picks[i]))
				{
					return Fail("所选词条不在「" + suit.Label + "」的可选范围内");
				}
			}
		}
		List<string> done = new List<string>();
		foreach (SupportCardExcel card in suit.Cards)
		{
			uint cardLevel = ((card.MaxLevel > 0) ? card.MaxLevel : 1u);
			GameSupportCardInfo info = player.InventoryManager.AddSupportCardItem(card.Detail, card.Particular, card.Level, cardLevel, false).GetAwaiter().GetResult();
			if (info == null)
			{
				return Fail("发放失败：找不到「" + CardName(card, Lang) + "」的模板");
			}
			int poolCount = card.AffixPool?.Count ?? 0;
			for (int i = 0; i < 3; i++)
			{
				if (i < poolCount && picks[i] > 0)
				{
					SupportAffixStateService.SetAffix(info, i + 1, (uint)picks[i], MaxTier(picks[i]));
				}
				else
				{
					SupportAffixStateService.ClearAffix(info, i + 1);
				}
			}
			// 待选位（4 = 满级重修、5 = 基础重修）清空，免得客户端看到「有未确认的新词条」。
			// 但新卡本来只有 3 对词条（Affixs 长度 6），ClearAffix 会先 EnsureCapacity 把它撑成 10，
			// 和存档里既有卡不一致，所以只在「本来就有这一格」时才清。
			ClearPendingSlot(info, 4);
			ClearPendingSlot(info, 5);
			info.AffixId = 0u;
			granted.Add(info);
			string cardName = CardName(card, Lang);
			done.Add(string.IsNullOrEmpty(cardName) ? ("# " + info.UniqueId) : cardName);
		}
		DatabaseHelper.SaveDatabaseType(player.InventoryManager.InventoryData);
		return new JsonObject
		{
			["ok"] = true,
			["count"] = (long)granted.Count,
			["suit"] = suit.Label,
			["cards"] = new JsonArray(granted.Select((GameSupportCardInfo x) => (JsonNode)new JsonObject
			{
				["uid"] = (long)x.UniqueId,
				["level"] = (long)x.Level
			}).ToArray()),
			["message"] = "已发放「" + suit.Label + "」整套 " + granted.Count + " 件（" + string.Join(" / ", done) + "），词条全部最高档"
		};
	}

	/// <summary>
	/// 清空某个「待选位」，但只在数组本来就有这一格时才动。
	/// 直接调 ClearAffix 会先 EnsureCapacity 把 3 对词条的卡（长度 6）撑成 5 对（长度 10）。
	/// </summary>
	private static void ClearPendingSlot(GameSupportCardInfo card, int logicalSlot)
	{
		if (card.Affixs != null && card.Affixs.Count >= logicalSlot * 2)
		{
			SupportAffixStateService.ClearAffix(card, logicalSlot);
		}
	}

	private static JsonObject Fail(string message)
	{
		return new JsonObject
		{
			["ok"] = false,
			["message"] = message
		};
	}
}
