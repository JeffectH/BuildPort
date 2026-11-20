using System.Reflection;

namespace BuildPort.Gui;

public enum UiLanguage
{
    English,
    Russian,
}

/// <summary>
/// Every string the GUI shows, in English and Russian. <see cref="Language"/> is set at startup from the
/// saved settings and again when the user switches it; <see cref="Loc.Refresh"/> then updates the bound text.
/// </summary>
public static class UiText
{
    public static UiLanguage Language { get; set; } = UiLanguage.English;

    private static string T(string en, string ru) => Language == UiLanguage.Russian ? ru : en;

    public static string AppTitle => "BuildPort";

    // InformationalVersion carries a "+<commit sha>" suffix from the SDK; the window shows only the SemVer part.
    public static string AppVersion { get; } = "v" + (typeof(UiText).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? throw new InvalidOperationException("Assembly has no informational version."));

    public static string VersionLabel => T("Version:", "Версия:");
    public static string GameLabel => T("Game:", "Игра:");
    public static string DescriptionLabel => T("Description:", "Описание:");
    public static string DescriptionHint => T(
        "Shared by every platform. {version} and {game} are filled in automatically",
        "Общее для всех площадок. {version} и {game} подставятся сами");
    public static string FinalDescriptionLabel => T("Will send:", "Уйдёт:");
    public static string DescriptionInvalid => T("Description error:", "Ошибка в описании:");
    public static string UploadAllButton => T("Upload all", "Всё сразу");
    public static string CancelAllButton => T("Cancel all", "Отменить всё");
    public static string IncludeInAll => T("Include in “Upload all”", "Включить в «Всё сразу»");

    public static string BuildFolderLabel => T("Build folder:", "Папка билда:");
    public static string BrowseButton => T("Browse…", "Обзор…");
    public static string CreateButton => T("Create", "Создать");
    public static string FolderCreated => T("Folder created:", "Создана папка:");
    public static string FolderAlreadyExists => T("Folder already exists:", "Папка уже существует:");
    public static string FolderCreateFailed => T("Could not create the folder.", "Не удалось создать папку.");
    public static string ToolsTabTitle => T("TOOLS", "ИНСТРУМЕНТЫ");
    public static string ToolsIntro => T(
        "The platform programs BuildPort uploads builds with. Enter the path to an existing one, or press “Install” and pick a folder: the program is downloaded into a subfolder and the path is filled in for you.",
        "Программы площадок, которыми BuildPort загружает билды. Укажите путь к готовой или нажмите «Установить» и выберите папку: программа скачается в её подпапку, а путь подставится сам.");
    public static string InstallButton => T("Install", "Установить");
    public static string ToolFound => T("found", "найден");
    public static string ToolNotFound => T("not found", "не найден");
    public static string ToolDownloading => T("Downloading and unpacking…", "Скачиваю и распаковываю…");
    public static string ToolInstalled => T("Installed to", "Установлено в");
    public static string ToolSteamCmd => "steamcmd (Steam)";
    public static string ToolBsTool => "bstool (VK Play)";
    public static string ToolBuildTool => "buildtool (RTGames)";
    public static string ToolSourceLabel => T("Source:", "Источник:");
    public static string ToolPathRequired(string toolLabel) => T(
        $"No path set for “{toolLabel}”. Set it on the “Tools” tab.",
        $"Не указан путь к инструменту «{toolLabel}». Задайте его на вкладке «Инструменты».");
    public static string SteamCmdDownloading => T(
        "steamcmd not found, downloading it from Valve…",
        "steamcmd не найден, скачиваю с сайта Valve…");

    public static string SteamAppIdLabel => "App ID:";
    public static string SteamDepotIdLabel => "Depot ID:";
    public static string SteamProfileLabel => T("Profile:", "Профиль:");
    public static string NewProfileHint => T("new profile", "новый профиль");
    public static string AddProfileButton => T("Add", "Добавить");
    public static string RemoveProfileButton => T("Remove", "Удалить");
    public static string SteamBranchLabel => T("Branch (SetLive):", "Ветка (SetLive):");
    public static string NoBranchChoice => T("(do not set live)", "(не публиковать)");
    public static string BranchWord => T("branch", "ветка");
    public static string NewBranchHint => T("new branch", "новая ветка");
    public static string AddBranchButton => T("Add", "Добавить");
    public static string RemoveBranchButton => T("Remove", "Удалить");
    public static string BranchInvalid => T(
        "A branch name must not contain spaces or quotes.",
        "Имя ветки не должно содержать пробелов и кавычек.");
    public static string SteamUsernameLabel => T("Steam login:", "Логин Steam:");
    public static string SteamPasswordLabel => T("Steam password:", "Пароль Steam:");

    public static string VkAssemblyLabel => T("Assembly folder:", "Папка Assembly:");
    public static string VkTokenLabel => T("VK Play token:", "Токен VK Play:");
    public static string VkTokenWarning => T(
        "bstool takes the token on the command line: it is visible in the process list, and bstool itself writes the command to its main.log.",
        "bstool принимает токен в командной строке: его видно в списке процессов, а сам bstool пишет команду в свой main.log.");

    public static string RtArtifactsLabel => T("Artifacts folder:", "Папка артефактов:");
    public static string RtArtifactsHint => T(
        "Outside the build folder. Empty means the BuildPort folder",
        "Вне папки билда. Пусто — папка BuildPort");
    public static string RtTokenLabel => T("RTGames token:", "Токен RTGames:");

    public static string RememberSecret => T("Remember", "Запомнить");
    public static string SecretHint => T("Empty uses the saved value", "Пусто — взять сохранённое значение");
    public static string SecretHintShort => T("or the saved one", "или сохранённый");

    public static string ValidateButton => T("Check", "Проверить");
    public static string UploadButton => T("Upload", "Загрузить");
    public static string CancelButton => T("Cancel", "Отмена");

    public static string StatusWaiting => T("Waiting", "Ожидает");
    public static string StatusChecking => T("Checking…", "Проверка…");
    public static string StatusReady => T("Ready to upload", "Готов к загрузке");
    public static string StatusPreflightFailed => T("Check failed", "Ошибка проверки");
    public static string StatusUploading => T("Uploading…", "Загрузка…");
    public static string StatusSucceeded => T("Succeeded", "Успешно");
    public static string StatusFailed => T("Failed", "Ошибка");
    public static string StatusSkipped => T("Skipped", "Пропущен");

    public static string CopyLinkButton => T("Copy", "Копировать");
    public static string DismissRunButton => "✕";

    public static string ConfirmPublishTitle => T("Confirm upload", "Подтвердите загрузку");
    public static string ConfirmPublishIrreversibleNotice => T(
        "A store upload cannot be undone. A build uploaded to Steam cannot be withdrawn.",
        "Отменить загрузку в магазин нельзя. Залитый в Steam билд не отзывается.");
    public static string ConfirmPublishListHeader => T(
        "The build will go to these platforms:",
        "Билд уедет в следующие площадки:");
    public static string ConfirmButton => T("Upload", "Загрузить");
    public static string CancelDialogButton => T("Cancel", "Отмена");

    public static string ResultTabSucceeded => T("Upload completed successfully.", "Загрузка завершена успешно.");
    public static string ResultTabFailed => T("Upload failed. See the log for details.", "Загрузка не удалась. Подробности в журнале.");
    public static string ResultBlockedByPreflight => T(
        "Upload blocked by the check. Nothing was uploaded.",
        "Загрузка заблокирована проверкой. Ничего не загружено.");
    public static string ValidationSucceeded => T("Check passed.", "Проверка прошла успешно.");
    public static string ValidationFailed => T("Check found problems.", "Проверка обнаружила проблемы.");
    public static string OperationCancelled => T("Operation cancelled.", "Операция отменена.");

    public static string VersionRequired => T(
        "Enter the version in the “Version” field at the top of the window.",
        "Укажите версию в поле «Версия» вверху окна.");
    public static string BuildFolderRequired => T("Specify the build folder.", "Укажите папку билда.");
    public static string SteamUsernameRequired => T("Enter the Steam login.", "Укажите логин Steam.");
    public static string SteamIdsRequired => T("Enter the App ID and Depot ID.", "Укажите App ID и Depot ID.");
    public static string VkAssemblyRequired => T(
        "Specify the Assembly folder (the one containing build.ini).",
        "Укажите папку Assembly (в ней лежит build.ini).");
    public static string NoKeystoreAvailable => T(
        "This system has no secret store: the value was used for this upload only and was not saved.",
        "В этой системе нет хранилища секретов: значение использовано только для этой загрузки и не сохранено.");

    public static string LogCopyButton => T("Copy log", "Копировать лог");
    public static string LogClearButton => T("Clear", "Очистить");

    public static string PromptOk => T("OK", "ОК");
    public static string PromptCancel => T("Cancel", "Отмена");

    public static string UnhandledErrorTitle => T("Unexpected error", "Непредвиденная ошибка");

    public static string AppSubtitle => T(
        "Publish a build to Steam, VK Play and RTGames",
        "Публикация сборки в Steam, VK Play и «Игры Ростелеком»");
    public static string ToolsAllFound => T("All tools found", "Инструменты найдены");
    public static string ToolsSomeMissing => T("Some tools are missing", "Не все инструменты найдены");
    public static string DismissErrorButton => T("Dismiss", "Скрыть");
    public static string ClosingWhileBusyTitle => T("Operation in progress", "Операция выполняется");
    public static string ClosingWhileBusyMessage => T(
        "An upload is in progress. Abort it and close the window?",
        "Сейчас выполняется загрузка. Прервать её и закрыть окно?");
    public static string YesButton => T("Yes", "Да");
    public static string NoButton => T("No", "Нет");

    public static string TipUploadAll => T(
        "Check and upload every platform marked for “Upload all”. Asks for confirmation before uploading.",
        "Проверить и загрузить все площадки, отмеченные для «Всё сразу». Перед загрузкой попросит подтверждение.");
    public static string TipCancelAll => T("Stop every running check and upload.", "Остановить все идущие проверки и загрузки.");
    public static string TipVersion => T(
        "Build version. Substituted for {version} in the description.",
        "Версия билда. Подставляется вместо {version} в описании.");
    public static string TipGame => T(
        "Game name. Substituted for {game} in the description.",
        "Название игры. Подставляется вместо {game} в описании.");
    public static string TipToolsStatus => T(
        "Whether the platform upload programs are found. Paths are set on the “Tools” tab.",
        "Найдены ли программы загрузки площадок. Пути задаются на вкладке «Инструменты».");
    public static string TipValidate => T(
        "Check the fields and the build folder without uploading anything.",
        "Проверить поля и папку билда, ничего не загружая.");
    public static string TipUpload => T(
        "Check, then upload this platform's build. Asks for confirmation before uploading.",
        "Проверить и загрузить билд на эту площадку. Перед загрузкой попросит подтверждение.");
    public static string TipCancel => T("Stop this platform's check or upload.", "Остановить проверку или загрузку этой площадки.");
    public static string TipIncludeInAll => T(
        "When on, “Upload all” also uploads this platform.",
        "Если включено, «Всё сразу» загрузит и эту площадку.");
    public static string TipRememberSecret => T(
        "Save the value encrypted under your Windows account, so the field can be left empty next time.",
        "Сохранить значение в зашифрованном виде под вашей учётной записью Windows, чтобы в следующий раз оставить поле пустым.");
    public static string TipCreateFolder => T(
        "Create the folder typed in the field. With the field empty, the folder is created next to the build folder.",
        "Создать папку, указанную в поле. Если поле пустое, папка создастся рядом с папкой билда.");
    public static string TipSteamAppId => T(
        "The Steamworks app to upload to.",
        "Приложение Steamworks, в которое загружать билд.");
    public static string TipSteamDepotId => T(
        "The Steamworks depot that receives the build files.",
        "Депо Steamworks, в которое попадут файлы билда.");
    public static string TipSteamBranch => T(
        "After upload, the build is set live on this branch. “(do not set live)” only uploads it.",
        "После загрузки билд публикуется в этой ветке. «(не публиковать)» — только загрузить.");
    public static string TipRemoveBranch => T("Remove the selected branch from the list.", "Убрать выбранную ветку из списка.");
    public static string TipAddBranch => T("Add the typed branch name to the list.", "Добавить введённое имя ветки в список.");
    public static string TipSteamProfile => T(
        "A preset of App ID, Depot ID, build folder and branches for one target (PC, Steam Deck, macOS, a playtest build…).",
        "Набор App ID, Depot ID, папки билда и веток для одной цели (PC, Steam Deck, macOS, плейтест и т.д.).");
    public static string TipRemoveProfile => T("Remove the selected profile.", "Удалить выбранный профиль.");
    public static string TipAddProfile => T("Add a new profile with the typed name.", "Добавить новый профиль с введённым именем.");
    public static string TipVkAssembly => T(
        "The folder containing build.ini, which bstool uploads with.",
        "Папка с build.ini, с которой работает bstool.");
    public static string TipRtArtifacts => T(
        "Where buildtool puts its work files. Must be outside the build folder.",
        "Куда buildtool складывает рабочие файлы. Должна быть вне папки билда.");
    public static string TipInstallTool => T(
        "Pick a folder: the program is downloaded into a subfolder of it and the path is filled in.",
        "Выберите папку: программа скачается в её подпапку, а путь подставится сам.");
    public static string TipCopyLink => T("Copy the build's public link.", "Скопировать публичную ссылку на билд.");
    public static string TipDismissRun => T("Remove this line from the list.", "Убрать строку из списка.");

    public static string SettingsTabTitle => T("SETTINGS", "НАСТРОЙКИ");
    public static string LanguageLabel => T("Interface language:", "Язык интерфейса:");
}
