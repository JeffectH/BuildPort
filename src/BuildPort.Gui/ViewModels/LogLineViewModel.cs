using BuildPort.Core.Diagnostics;

namespace BuildPort.Gui.ViewModels;

public sealed record LogLineViewModel(LogLevel Level, string Text);
