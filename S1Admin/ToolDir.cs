using System;
using System.IO;

namespace S1Admin;

/// <summary>
/// 第 624 节：工具目录名的唯一入口。
///
/// 起因（第 621 节实证）：整合包把客户端补丁脚本放在 &lt;包&gt;\工具\bp，
/// 而 Windows 上客户端 Lua 的 io.open 走 C 运行时的 ANSI(GBK) fopen，
/// 拿到 UTF-8 编码的「工具」两个字打不开文件，报 "No such file or directory"，
/// 于是整包 18 个补丁一个都不加载（卡 3 秒、武器等阶、boss 词条、测评 999 全静默失效）。
///
/// 第 621 节先用「镜像到 %ProgramData%\MikuSB\bp-&lt;hash&gt;」绕过；本节直接把目录名
/// 改成纯 ASCII 的 GongJu，从根上不再有编码问题，镜像只作为最后兜底保留。
///
/// 兼容：已经发出去的包（v1.3 / v1.4 / 各种诊断补丁）里目录仍叫「工具」，
/// 所以这里两个名字都认，优先 GongJu，找不到再退「工具」。
/// </summary>
internal static class ToolDir
{
	/// <summary>新目录名：纯 ASCII，客户端 Lua 可直接寻址。</summary>
	public const string NewName = "GongJu";

	/// <summary>旧目录名：老包里还是这个，保留回落。</summary>
	public const string OldName = "工具";

	/// <summary>按优先级返回两个候选名字。</summary>
	public static readonly string[] Names = new string[] { NewName, OldName };

	/// <summary>
	/// 在 root 下找工具目录，返回实际存在的那个；两个都不存在时返回 GongJu 的完整路径
	/// （调用方通常只关心「拼出来的路径对不对」，不存在时也应有确定值）。
	/// </summary>
	public static string Resolve(string root)
	{
		foreach (string name in Names)
		{
			try
			{
				string dir = Path.Combine(root, name);
				if (Directory.Exists(dir))
				{
					return dir;
				}
			}
			catch
			{
			}
		}
		return Path.Combine(root, NewName);
	}

	/// <summary>
	/// 在 root 下的工具目录里找子目录（如 bp），按「GongJu 优先、工具回落」逐个试。
	/// 都不存在时返回 GongJu 下的路径。
	/// </summary>
	public static string ResolveSub(string root, string sub)
	{
		foreach (string name in Names)
		{
			try
			{
				string dir = Path.Combine(root, name, sub);
				if (Directory.Exists(dir))
				{
					return dir;
				}
			}
			catch
			{
			}
		}
		return Path.Combine(root, NewName, sub);
	}

	/// <summary>
	/// 在 root 下的工具目录里找文件（如 版本卡池固定表.json），按文件是否存在判断。
	/// 两个都没有时返回 GongJu 下的路径。
	/// </summary>
	public static string FindFile(string root, string fileName)
	{
		foreach (string name in Names)
		{
			try
			{
				string path = Path.Combine(root, name, fileName);
				if (File.Exists(path))
				{
					return path;
				}
			}
			catch
			{
			}
		}
		return Path.Combine(root, NewName, fileName);
	}
}
