using System.Text;

namespace BuildPort.Core.Targets.Steam;

public static class SteamBuildScriptGenerator
{
    public static string Generate(SteamBuildScript script)
    {
        var builder = new StringBuilder();

        builder.Append("\"AppBuild\"\n");
        builder.Append("{\n");
        AppendField(builder, 1, "AppID", script.AppId);
        AppendField(builder, 1, "Desc", script.Description);
        AppendField(builder, 1, "ContentRoot", script.ContentRoot);
        AppendField(builder, 1, "BuildOutput", script.BuildOutput);
        AppendField(builder, 1, "SetLive", script.Branch ?? string.Empty);
        builder.Append('\n');

        builder.Append(Indent(1)).Append("\"Depots\"\n");
        builder.Append(Indent(1)).Append("{\n");
        builder.Append(Indent(2)).Append('"').Append(Escape(script.DepotId)).Append("\"\n");
        builder.Append(Indent(2)).Append("{\n");

        builder.Append(Indent(3)).Append("\"FileMapping\"\n");
        builder.Append(Indent(3)).Append("{\n");
        AppendField(builder, 4, "LocalPath", "*");
        AppendField(builder, 4, "DepotPath", ".");
        AppendField(builder, 4, "Recursive", "1");
        builder.Append(Indent(3)).Append("}\n");

        foreach (var exclusion in script.FileExclusions)
        {
            AppendField(builder, 3, "FileExclusion", exclusion);
        }

        builder.Append(Indent(2)).Append("}\n");
        builder.Append(Indent(1)).Append("}\n");
        builder.Append("}\n");

        return builder.ToString();
    }

    private static void AppendField(StringBuilder builder, int depth, string key, string value)
        => builder.Append(Indent(depth)).Append('"').Append(key).Append("\" \"").Append(Escape(value)).Append("\"\n");

    private static string Indent(int depth) => new(' ', depth * 4);

    private static string Escape(string value) => value.Replace("\"", "\\\"");
}
