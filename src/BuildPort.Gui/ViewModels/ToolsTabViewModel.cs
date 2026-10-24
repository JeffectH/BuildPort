using BuildPort.Core.Tools;
using BuildPort.Gui.Services;

namespace BuildPort.Gui.ViewModels;

/// <summary>The «Инструменты» tab: the vendor programs every platform tab shells out to, set up once.</summary>
public sealed class ToolsTabViewModel
{
    public ToolsTabViewModel(ToolsSettings settings, GuiDialogs dialogs, IToolInstaller installer)
    {
        SteamCmd = new ToolRowViewModel(ToolRegistry.SteamCmd, UiText.ToolSteamCmd, settings.SteamCmdPath, dialogs, installer);
        BsTool = new ToolRowViewModel(ToolRegistry.BsTool, UiText.ToolBsTool, settings.BsToolPath, dialogs, installer);
        BuildTool = new ToolRowViewModel(ToolRegistry.BuildTool, UiText.ToolBuildTool, settings.BuildToolPath, dialogs, installer);
        Rows = [SteamCmd, BsTool, BuildTool];
    }

    public ToolRowViewModel SteamCmd { get; }

    public ToolRowViewModel BsTool { get; }

    public ToolRowViewModel BuildTool { get; }

    public IReadOnlyList<ToolRowViewModel> Rows { get; }

    public string PathFor(string toolId)
        => Rows.First(r => r.ToolId == toolId).Path.Trim();

    public ToolsSettings ToSettings() => new()
    {
        SteamCmdPath = SteamCmd.Path.Trim(),
        BsToolPath = BsTool.Path.Trim(),
        BuildToolPath = BuildTool.Path.Trim(),
    };
}
