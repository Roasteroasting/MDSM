namespace MDSM.Core;

public enum GameState
{
    MainMenu,
    WorldCreation,
    WorldSelection,
    WorldRename,
    WorldDeleteConfirmation,
    Playing,
    Inventory,
    Paused,
    Death,
    Settings,
    Controls,
    About,
    Sleeping,
    Command,
    SignEditing,
    Multiplayer,
    HostMultiplayer
}

internal enum MenuAction
{
    None,
    NewWorld,
    SelectWorld,
    OpenMultiplayer,
    ConnectDirect,
    ConnectLan,
    RefreshLan,
    OpenHostMultiplayer,
    ToggleHosting,
    Disconnect,
    CreateWorld,
    LoadWorld,
    RenameWorld,
    ConfirmRename,
    DeleteWorld,
    ConfirmDelete,
    OpenSavesFolder,
    Back,
    Resume,
    Respawn,
    Save,
    SaveAndReturn,
    Exit,
    OpenSettings,
    SettingsChanged,
    OpenControls,
    OpenAbout,
    LeaveBed
}
