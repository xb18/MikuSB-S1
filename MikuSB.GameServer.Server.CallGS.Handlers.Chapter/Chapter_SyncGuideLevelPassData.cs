using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MikuSB.Database;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;

namespace MikuSB.GameServer.Server.CallGS.Handlers.Chapter;

[CallGSApi("Chapter_SyncGuideLevelPassData")]
public class Chapter_SyncGuideLevelPassData : ICallGSHandler
{
	private const uint PassGroupId = 22u;

	public async Task Handle(Connection connection, string param, ushort seqNo)
	{
		PlayerInstance player = connection.Player;
		if (player == null)
		{
			return;
		}
		try
		{
			if (!(JsonNode.Parse(param)?["tbData"] is JsonArray data))
			{
				return;
			}
			NtfSyncPlayer sync = new NtfSyncPlayer();
			foreach (JsonNode node in data)
			{
				JsonArray row = node as JsonArray;
				if (row != null && row.Count >= 2 && uint.TryParse(row[0]?.ToString(), out var levelId) && levelId != 0 && uint.TryParse(row[1]?.ToString(), out var passTime) && passTime != 0)
				{
					player.SetAttr(22u, levelId, passTime);
					sync.Custom[player.ToPackedAttrKey(22u, levelId)] = passTime;
					sync.Custom[player.ToShiftedAttrKey(22u, levelId)] = passTime;
					// 第 638 节：这条同步只补通关时间（22）不补完成状态（21），
					// 剧情关就一直缺「剧情完成位」256，章节面板进度差几格。
					// 客户端本地有记录的剧情关在这里补一次，重登即可自愈。
					if (ChapterLevelState.IsPlotLevel(levelId) && player.Attributes.GetValue(21u, levelId) != ChapterLevelState.PlotCompletedState)
					{
						player.SetAttr(21u, levelId, ChapterLevelState.PlotCompletedState);
						sync.Custom[player.ToPackedAttrKey(21u, levelId)] = ChapterLevelState.PlotCompletedState;
						sync.Custom[player.ToShiftedAttrKey(21u, levelId)] = ChapterLevelState.PlotCompletedState;
					}
				}
			}
			DatabaseHelper.SaveDatabaseType(player.Data);
			if (sync.Custom.Count > 0)
			{
				await connection.SendPacket(1004, sync, 0);
			}
		}
		catch
		{
		}
	}
}
