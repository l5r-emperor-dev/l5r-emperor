using Godot;
using L5R.Core;
namespace L5R.Client;

// Issue #1764: what the player sees when the game and the server are different versions. MatchSession decides which case it is.
public partial class Main
{
    /// <summary>Fixed here, because a server must never say where to download the game. The page lists every release: GitHub's "latest" one may be an art pack.</summary>
    private const string DownloadsPage = "https://github.com/l5r-emperor-dev/l5r-emperor/releases";
    private static void OpenDownloads() => OS.ShellOpen(DownloadsPage);
    private Button DownloadButton() => UpdateButton(); // issue #1858

    private AcceptDialog? _onlineDialog, _versionDialog;
    private CanvasLayer? _updateLayer;
    private bool _updateDismissed;

    /// <summary>The private match window shows the message itself; anywhere else it gets a window of its own.</summary>
    private void HearVersionProblem()
    {
        if (_session.VersionProblem is not { } problem || (_onlineDialog is not null && IsInstanceValid(_onlineDialog) && !_onlineDialog.IsQueuedForDeletion())) return;
        if (_session.Snapshot is null && !MenuVisible) ShowMainMenu();
        if (_versionDialog is not null && IsInstanceValid(_versionDialog)) _versionDialog.QueueFree();
        var (dialog, body) = Dialog("Online play", 560, 300); _versionDialog = dialog;
        body.AddChild(Palette.Wrapped(OnlineVersion.Message(problem), 21));
        if (problem is VersionFit.GameTooOld or VersionFit.Different) body.AddChild(DownloadButton());
    }

    /// <summary>The way back into a match whose connection is gone: Reconnect, or, when the versions do not fit, why it cannot work and what helps.</summary>
    private void AddReconnect(Container place)
    {
        var problem = _session.VersionProblem;
        if (problem is { } fit) place.AddChild(Palette.Wrapped(OnlineVersion.Message(fit), 16, Palette.Gold));
        if (problem is VersionFit.GameTooOld or VersionFit.Different) place.AddChild(DownloadButton());
        if (problem != VersionFit.GameTooOld) place.AddChild(SidebarSkin.Button(problem is null ? "Reconnect" : "Try again", () => _ = Reconnect(), true));
    }

    /// <summary>A strip at the top that blocks nothing. Dismissed, it stays away until the game is started again.</summary>
    private void ShowUpdateNotice()
    {
        if (_updateStage != UpdateStage.None) return; // the game is getting the update itself (issue #1858)
        if (_updateDismissed || (_updateLayer is not null && IsInstanceValid(_updateLayer))) return;
        var layer = _updateLayer = new CanvasLayer { Layer = 58 }; AddChild(layer);
        var place = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; layer.AddChild(place); place.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide); place.OffsetTop = 112; // below the phase track and its status line
        var panel = new PanelContainer { Name = "UpdateNotice", Theme = SidebarSkin.Theme(), MouseFilter = Control.MouseFilterEnum.Stop }; panel.AddToGroup(OverTable); place.AddChild(panel);
        var skin = SidebarSkin.Surface(true); skin.ContentMarginLeft = skin.ContentMarginRight = 16; skin.ContentMarginTop = skin.ContentMarginBottom = 8; panel.AddThemeStyleboxOverride("panel", skin);
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 12); panel.AddChild(row);
        var text = Palette.Text(OnlineVersion.Message(VersionFit.OlderButAccepted), 17); text.VerticalAlignment = VerticalAlignment.Center; row.AddChild(text);
        foreach (var button in new[] { SidebarSkin.Button("Download", OpenDownloads), SidebarSkin.Button("Dismiss", () => { _updateDismissed = true; layer.QueueFree(); _updateLayer = null; }) })
        { button.AutowrapMode = TextServer.AutowrapMode.Off; button.CustomMinimumSize = new Vector2(130, 44); row.AddChild(button); }
    }
}
