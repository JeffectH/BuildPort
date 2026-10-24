namespace BuildPort.Gui;

public static class UiText
{
    public const string AppTitle = "BuildPort";

    public const string VersionLabel = "Версия:";
    public const string DescriptionLabel = "Описание:";
    public const string DescriptionHint = "Общее для всех площадок. {version} и {game} подставятся сами";
    public const string FinalDescriptionLabel = "Уйдёт:";
    public const string DescriptionInvalid = "Ошибка в описании:";
    public const string UploadAllButton = "Всё сразу";
    public const string CancelAllButton = "Отменить всё";
    public const string IncludeInAll = "Включить в «Всё сразу»";

    public const string BuildFolderLabel = "Папка билда:";
    public const string BrowseButton = "Обзор…";
    public const string CreateButton = "Создать";
    public const string FolderCreated = "Создана папка:";
    public const string FolderAlreadyExists = "Папка уже существует:";
    public const string FolderCreateFailed = "Не удалось создать папку.";
    public const string ToolsTabTitle = "ИНСТРУМЕНТЫ";
    public const string ToolsIntro =
        "Программы площадок, которыми BuildPort загружает билды. Укажите путь к готовой или нажмите «Установить» и выберите папку: программа скачается в её подпапку, а путь подставится сам.";
    public const string InstallButton = "Установить";
    public const string ToolFound = "найден";
    public const string ToolNotFound = "не найден";
    public const string ToolDownloading = "Скачиваю и распаковываю…";
    public const string ToolInstalled = "Установлено в";
    public const string ToolSteamCmd = "steamcmd (Steam)";
    public const string ToolBsTool = "bstool (VK Play)";
    public const string ToolBuildTool = "buildtool (RTGames)";
    public const string ToolSourceLabel = "Источник:";
    public static string ToolPathRequired(string toolLabel) => $"Не указан путь к инструменту «{toolLabel}». Задайте его на вкладке «Инструменты».";
    public const string SteamCmdDownloading = "steamcmd не найден, скачиваю с сайта Valve…";

    public const string SteamAppLabel = "Приложение:";
    public const string SteamPlatformLabel = "Платформа:";
    public const string SteamAppIdLabel = "App ID:";
    public const string SteamDepotIdLabel = "Depot ID:";
    public const string SteamBranchLabel = "Ветка (SetLive):";
    public const string NoBranchChoice = "(не публиковать)";
    public const string BranchWord = "ветка";
    public const string NewBranchHint = "новая ветка";
    public const string AddBranchButton = "Добавить";
    public const string RemoveBranchButton = "Удалить";
    public const string BranchInvalid = "Имя ветки не должно содержать пробелов и кавычек.";
    public const string SteamUsernameLabel = "Логин Steam:";
    public const string SteamPasswordLabel = "Пароль Steam:";

    public const string VkAssemblyLabel = "Папка Assembly:";
    public const string VkTokenLabel = "Токен VK Play:";
    public const string VkTokenWarning =
        "bstool принимает токен в командной строке: его видно в списке процессов, а сам bstool пишет команду в свой main.log.";

    public const string RtArtifactsLabel = "Папка артефактов:";
    public const string RtArtifactsHint = "Вне папки билда. Пусто — папка BuildPort";
    public const string RtTokenLabel = "Токен RTGames:";

    public const string RememberSecret = "Запомнить";
    public const string SecretHint = "Пусто — взять сохранённое значение";
    public const string SecretHintShort = "или сохранённый";

    public const string ValidateButton = "Проверить";
    public const string UploadButton = "Загрузить";
    public const string CancelButton = "Отмена";

    public const string StatusWaiting = "Ожидает";
    public const string StatusChecking = "Проверка…";
    public const string StatusReady = "Готов к загрузке";
    public const string StatusPreflightFailed = "Ошибка проверки";
    public const string StatusUploading = "Загрузка…";
    public const string StatusSucceeded = "Успешно";
    public const string StatusFailed = "Ошибка";
    public const string StatusSkipped = "Пропущен";

    public const string CopyLinkButton = "Копировать";
    public const string DismissRunButton = "✕";

    public const string ConfirmPublishTitle = "Подтвердите загрузку";
    public const string ConfirmPublishIrreversibleNotice =
        "Отменить загрузку в магазин нельзя. Залитый в Steam билд не отзывается.";
    public const string ConfirmPublishListHeader = "Билд уедет в следующие площадки:";
    public const string ConfirmButton = "Загрузить";
    public const string CancelDialogButton = "Отмена";

    public const string ResultTabSucceeded = "Загрузка завершена успешно.";
    public const string ResultTabFailed = "Загрузка не удалась. Подробности в журнале.";
    public const string ResultBlockedByPreflight = "Загрузка заблокирована проверкой. Ничего не загружено.";
    public const string ValidationSucceeded = "Проверка прошла успешно.";
    public const string ValidationFailed = "Проверка обнаружила проблемы.";
    public const string OperationCancelled = "Операция отменена.";

    public const string VersionRequired = "Укажите версию в поле «Версия» вверху окна.";
    public const string BuildFolderRequired = "Укажите папку билда.";
    public const string SteamUsernameRequired = "Укажите логин Steam.";
    public const string SteamIdsRequired = "Укажите App ID и Depot ID.";
    public const string VkAssemblyRequired = "Укажите папку Assembly (в ней лежит build.ini).";
    public const string NoKeystoreAvailable =
        "В этой системе нет хранилища секретов: значение использовано только для этой загрузки и не сохранено.";

    public const string LogCopyButton = "Копировать лог";
    public const string LogClearButton = "Очистить";

    public const string PromptOk = "ОК";
    public const string PromptCancel = "Отмена";

    public const string UnhandledErrorTitle = "Непредвиденная ошибка";

    public const string AppSubtitle = "Публикация сборки в Steam, VK Play и «Игры Ростелеком»";
    public const string ToolsAllFound = "Инструменты найдены";
    public const string ToolsSomeMissing = "Не все инструменты найдены";
    public const string DismissErrorButton = "Скрыть";
    public const string ClosingWhileBusyTitle = "Операция выполняется";
    public const string ClosingWhileBusyMessage =
        "Сейчас выполняется загрузка. Прервать её и закрыть окно?";
    public const string YesButton = "Да";
    public const string NoButton = "Нет";
}
