using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MikuSB.Database;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;

namespace MikuSB.GameServer.Server.CallGS.Handlers.House;

/// <summary>
/// 基地「进入地点设置」（2026-11-29 新增，修复记录第 612 节）。
///
/// 客户端界面：UMG\House\umg_dorm_born_area_select.lua（标题「基地进入地点设置」）。
/// 点「确认」时 Confirm() 按每个已选区域的 HouseKeyConfigList[AreaId].BornAreaBit
/// 拼成位图，发：
///   House_Request {"FuncName":"SetBornArea","BornArea":&lt;bitmask&gt;,"BornArea_Girl":&lt;bitmask&gt;}
/// 实测报文（14:38:53）：{"BornArea":64,"FuncName":"SetBornArea","BornArea_Girl":0}
///
/// 客户端回读走 HouseStorage:GetHouseAttribute(HouseInfoOffset.xxx)（探针实测：
///   BornArea=188、BornArea_GirlBegin=186、BornArea_GirlEnd=187），
/// 该接口内部转成 me:GetAttribute(101, HouseInfoStart(3000) + offset)，
/// 因此真实属性号是 3188 / 3186 / 3187，见下方常量。
/// 回调名 OnSetBornAreaSuccess（探针 dump HouseMessageHandle 确认，只有这一个 born 回调）。
///
/// 旧服务端没有这个 FuncName 的处理器，House_Request 兜底回了个合成成功包，
/// 属性一条都没写 —— 于是界面里勾了、点确认也"成功"，重开又是全空，表现为「无法设置」。
/// </summary>
[HouseFunc("SetBornArea")]
public class SetBornArea : IHouseFuncHandler
{
	/// <summary>
	/// 客户端 HouseStorage 的基址：GetHouseAttribute(offset) 内部是
	/// <c>me:GetAttribute(101, HouseInfoStart + offset)</c>（探针实测 HouseInfoStart=3000）。
	/// 所以真正落库的属性号必须加这 3000，直接写 offset 只会写到 101.188 这种无关号上。
	/// </summary>
	private const uint HouseInfoStart = 3000u;

	/// <summary>HouseInfoOffset.BornArea=188：进入地点位图（Hall=1/Massage=2/Hotspring=3/Pub=4/Beach=5/Arcade=6）。</summary>
	private const uint BornAreaSid = HouseInfoStart + 188u;

	/// <summary>HouseInfoOffset.BornArea_GirlBegin=186 / BornArea_GirlEnd=187：少女位图，占两个属性。</summary>
	private const uint GirlLowSid = HouseInfoStart + 186u;

	private const uint GirlHighSid = HouseInfoStart + 187u;

	public async Task Handle(Connection connection, string param)
	{
		PlayerInstance? player = connection.Player;
		if (player == null)
		{
			return;
		}
		JsonObject? root = HouseJson.ParseObject(param);
		if (root == null)
		{
			return;
		}
		// 原样保存，不做掩码：位定义在客户端 HouseKeyConfigList 里，
		// 服务端只要把它读回来的一模一样存下去即可，截位反而会丢地点。
		uint area = (uint)HouseJson.NumField(root, "BornArea");
		int girl = HouseJson.NumField(root, "BornArea_Girl");
		NtfSyncPlayer sync = new NtfSyncPlayer();
		// 第 612 节初版把位图写到了裸号 101.188/186/187（漏了 HouseInfoStart），
		// 那三个号与「进入地点」毫无关系，这里顺手把脏数据删掉，避免留下无意义的 Val。
		if (HouseAttr.Read(player, 188u) != 0u)
		{
			await HouseAttr.SetAsync(connection, 188u, 0u, sync, deleteIfZero: true);
		}
		await HouseAttr.SetAsync(connection, BornAreaSid, area, sync, deleteIfZero: area == 0u);
		await HouseAttr.SetAsync(connection, GirlLowSid, (uint)girl, sync, deleteIfZero: girl == 0);
		await HouseAttr.SetAsync(connection, GirlHighSid, (uint)((long)girl >> 32), sync, deleteIfZero: girl == 0);
		DatabaseHelper.SaveDatabaseType(player.Data);
		JsonObject rsp = new JsonObject
		{
			["FuncName"] = "OnSetBornAreaSuccess",
			["BornArea"] = HouseJson.NumField(root, "BornArea"),
			["BornArea_Girl"] = girl
		};
		await CallGSRouter.SendScript(connection, "House_Request", HouseRequestScript.Success(rsp), sync);
	}
}
