using System.Reflection;
namespace Anno1800IslandTool.UI;
public static class AppVersion
{
 public static string Current => typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "";
 public static string Title => "Anno1800IslandTool " + Current;
 public static string Label => "v" + Current;
}
