using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MikuSB.Data;
using MikuSB.Data.Excel;
using MikuSB.Database.Character;
using MikuSB.Enums.Item;
using MikuSB.Enums.Player;
using MikuSB.GameServer.Game.Player;
using MikuSB.GameServer.Server.Packet.Send.Misc;
using MikuSB.Internationalization;

namespace MikuSB.GameServer.Command.Commands;

[CommandInfo("girl", "Game.Command.Girl.Desc", "Game.Command.Girl.Usage", new string[] { "g" }, new PermEnum[]
{
	PermEnum.Admin,
	PermEnum.Support
})]
public class CommandGirl : ICommands
{
	[CommandMethod("add")]
	public async ValueTask AddGirl(CommandArg arg)
	{
		if (!(await arg.CheckOnlineTarget()))
		{
			return;
		}
		// 2026-12-01：单角色 / 单套装甲添加。参数 -p(装甲序号) / -l(等级) / -s(星级) 都改成真正生效，
		// 之前 -l 解析出来就被丢掉（AddCharacter 恒传 1 级），-p 因为 CommandArg.GetOption 的匹配问题恒为 1。
		int? pOpt = await arg.GetOption('p');
		if (!pOpt.HasValue)
		{
			return;
		}
		int particular = pOpt.GetValueOrDefault();
		int? lOpt = await arg.GetOption('l');
		if (!lOpt.HasValue)
		{
			return;
		}
		int level = Math.Clamp(lOpt.GetValueOrDefault(), 1, 80);
		int? sOpt = await arg.GetOption('s');
		if (!sOpt.HasValue)
		{
			return;
		}
		int star = Math.Clamp(sOpt.GetValueOrDefault(), 1, 9);
		int detail = arg.GetInt(0);
		PlayerInstance player = arg.Target.Player;
		List<CharacterInfo> girls = new List<CharacterInfo>();
		if (detail == -1)
		{
			foreach (CardExcel config in GameData.CardData.Values)
			{
				CharacterInfo character = await player.CharacterManager.AddCharacter((ItemTypeEnum)config.Genre, config.Detail, config.Particular, config.Level, (uint)star, sendPacket: false);
				if (character != null)
				{
					girls.Add(character);
				}
			}
		}
		else
		{
			if (particular < 1)
			{
				particular = 1;
			}
			bool inTable = GameData.CardData.Values.Any((CardExcel x) => (int)x.Genre == (int)ItemTypeEnum.TYPE_CARD && x.Detail == (uint)detail && x.Particular == (uint)particular);
			CharacterInfo girl = await player.CharacterManager.AddCharacter(ItemTypeEnum.TYPE_CARD, (uint)detail, (uint)particular, (uint)level, (uint)star, sendPacket: false);
			if (girl == null)
			{
				if (!inTable)
				{
					await arg.SendMsg(I18NManager.Translate("Game.Command.Girl.NotFound"));
				}
				else
				{
					await arg.SendMsg(string.Format("girl add: detail={0} particular={1} 已经拥有，未重复添加（等级 {2} / 星级 {3} 都没有改）。uid {4}。", detail, particular, level, star, player.Uid));
				}
				return;
			}
			girls.Add(girl);
		}
		if (girls.Count > 0)
		{
			await player.SendPacket(new PacketNtfCallScript(girls));
		}
		await arg.SendMsg(I18NManager.Translate("Game.Command.Girl.Added", girls.Count.ToString()));
	}

	[CommandMethod("level")]
	public async ValueTask UpdateGirlLevel(CommandArg arg)
	{
		if (!(await arg.CheckOnlineTarget()) || !(await arg.CheckArgCnt(2)))
		{
			return;
		}
		int guid = arg.GetInt(0);
		int level = arg.GetInt(1);
		level = Math.Clamp(level, 1, 80);
		PlayerInstance player = arg.Target.Player;
		List<CharacterInfo> girls = new List<CharacterInfo>();
		if (guid == -1)
		{
			foreach (CharacterInfo girl in player.CharacterManager.CharacterData.Characters)
			{
				girl.Level = (uint)level;
				girls.Add(girl);
			}
		}
		else
		{
			CharacterInfo girl2 = player.CharacterManager.GetCharacterByGUID((uint)guid);
			if (girl2 == null)
			{
				await arg.SendMsg(I18NManager.Translate("Game.Command.Girl.NotFound"));
				return;
			}
			girl2.Level = (uint)level;
			girls.Add(girl2);
		}
		if (girls.Count > 0)
		{
			await player.SendPacket(new PacketNtfCallScript(girls));
		}
		await arg.SendMsg(I18NManager.Translate("Game.Command.Girl.UpdateLevel", level.ToString(), girls.Count.ToString()));
	}

	[CommandMethod("neuronic")]
	public async ValueTask UpdateNeuronicLevel(CommandArg arg)
	{
		if (!(await arg.CheckOnlineTarget()) || !(await arg.CheckArgCnt(2)))
		{
			return;
		}
		int guid = arg.GetInt(0);
		int level = Math.Clamp(arg.GetInt(1), 0, 6);
		PlayerInstance player = arg.Target.Player;
		List<CharacterInfo> girls = new List<CharacterInfo>();
		List<uint> spines = new List<uint>();
		for (int i = 0; i < 6; i++)
		{
			spines.Add((i < level) ? 511u : 0u);
		}
		uint proLevel = (uint)(Enumerable.Count(spines, (uint x) => x == 511) / 2);
		if (guid == -1)
		{
			foreach (CharacterInfo girl in player.CharacterManager.CharacterData.Characters)
			{
				girl.Spines = spines;
				girl.ProLevel = proLevel;
				girls.Add(girl);
			}
		}
		else
		{
			CharacterInfo girl2 = player.CharacterManager.GetCharacterByGUID((uint)guid);
			if (girl2 == null)
			{
				await arg.SendMsg(I18NManager.Translate("Game.Command.Girl.NotFound"));
				return;
			}
			girl2.Spines = spines;
			girl2.ProLevel = proLevel;
			girls.Add(girl2);
		}
		if (girls.Count > 0)
		{
			await player.SendPacket(new PacketNtfCallScript(girls));
		}
		await arg.SendMsg(I18NManager.Translate("Game.Command.Girl.UpdateNeuronicLevel", level.ToString(), girls.Count.ToString()));
	}

	[CommandMethod("break")]
	public async ValueTask UpdateBreakLevel(CommandArg arg)
	{
		if (!(await arg.CheckOnlineTarget()) || !(await arg.CheckArgCnt(2)))
		{
			return;
		}
		int guid = arg.GetInt(0);
		int level = Math.Clamp(arg.GetInt(1), 0, 45);
		PlayerInstance player = arg.Target.Player;
		List<CharacterInfo> girls = new List<CharacterInfo>();
		if (guid == -1)
		{
			foreach (CharacterInfo girl in player.CharacterManager.CharacterData.Characters)
			{
				girl.Break = (uint)level;
				girls.Add(girl);
			}
		}
		else
		{
			CharacterInfo girl2 = player.CharacterManager.GetCharacterByGUID((uint)guid);
			if (girl2 == null)
			{
				await arg.SendMsg(I18NManager.Translate("Game.Command.Girl.NotFound"));
				return;
			}
			girl2.Break = (uint)level;
			girls.Add(girl2);
		}
		if (girls.Count > 0)
		{
			await player.SendPacket(new PacketNtfCallScript(girls));
		}
		await arg.SendMsg(I18NManager.Translate("Game.Command.Girl.UpdateBreakLevel", level.ToString(), girls.Count.ToString()));
	}
}
