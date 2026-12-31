using Godot;
using L5R.Core;

namespace L5R.Client;

/// <summary>Issue #1801, on engine views: a Follower shows its current Force on the card as a Personality does, and the mouseover of each names every bonus and penalty.</summary>
public partial class StatSourcesProbe : Control
{
    private readonly List<CardTile> _cards = [];
    private string _output = "";
    private double _clock;
    private int _step;

    public override void _Ready()
    {
        _output = OS.GetCmdlineUserArgs().Single(a => a.StartsWith("--output=", StringComparison.Ordinal))[9..];
        Theme = Palette.MakeTheme();
        AddChild(new TextureRect { Texture = GD.Load<Texture2D>("res://Art/navy-mat-v4.png"), Size = GetViewportRect().Size, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = MouseFilterEnum.Ignore });
        var engines = MatchEngine.CreateStatSourcesShowcase();
        for (var i = 0; i < 2; i++)
        {
            var home = engines[i].GetView(1).Players.SelectMany(p => p.Home).ToArray();
            var follower = home.Single(c => c.AttachedTo is not null && c.Id.StartsWith("stats-", StringComparison.Ordinal));
            var hero = home.Single(c => c.Id == follower.AttachedTo);
            foreach (var (card, column) in new[] { (hero, 0), (follower, 1) })
            {
                var tile = new CardTile(card, true, _ => { }, _ => { })
                {
                    Position = new Vector2(40 + (i * 2 + column) * 300, 60),
                    Size = new Vector2(270, 370),
                    FaceHeight = 360,
                    ReducedMotion = true,
                    TokenSourceName = id => home.FirstOrDefault(c => c.Id == id)?.Definition?.Name
                };
                AddChild(tile); _cards.Add(tile);
            }
        }
    }

    public override void _Process(double delta)
    {
        _clock += delta;
        if (_clock < 1.2) return;
        _clock = 0;
        try
        {
            if (_step > 0)
            {
                var card = _cards[_step + 1].Card;
                var shown = Labels(GetTree().Root).ToArray();
                foreach (var stat in StatSummary.StatsOf(card))
                    if (!shown.Contains(StatSummary.Text(card, stat))) throw new Exception($"The mouseover of {card.Definition!.Name} does not show its {stat}: {StatSummary.Text(card, stat)}");
                RenderingServer.ForceDraw(); GetViewport().GetTexture().GetImage().SavePng(_output.Replace(".png", $"-{_step}.png"));
                GD.Print(StatSummary.Text(card));
            }
            else
            {
                if (!_cards[1].ShowsFollowerForce || !_cards[3].ShowsFollowerForce) throw new Exception("A Follower does not show its Force");
                if (_cards[1].Card.Force == _cards[3].Card.Force) throw new Exception("The fixture does not change the Follower's Force");
                string[] sources = ["Zansho", "Costly Feud", "The Second City", "Defensive Stance"];
                var text = StatSummary.Text(_cards[2].Card) + StatSummary.Text(_cards[3].Card);
                if (sources.FirstOrDefault(s => !text.Contains(s, StringComparison.Ordinal)) is { } missing) throw new Exception("Not named: " + missing);
            }
            if (++_step == 3) { GD.Print("STAT_SOURCES_PASS: Follower Force on the card; both mouseovers name every source."); GetTree().Quit(); return; }
            var tile = _cards[_step + 1]; var point = tile.GetGlobalTransform() * new Vector2(tile.Size.X / 2, tile.Size.Y * .4f);
            if (_step == 1) GetViewport().NotifyMouseEntered();
            GetViewport().WarpMouse(point);
            GetViewport().PushInput(new InputEventMouseMotion { Position = point, GlobalPosition = point, Relative = Vector2.One }, true);
        }
        catch (Exception e) { GD.PushError(e.ToString()); GetViewport().GetTexture().GetImage().SavePng(_output + ".failure.png"); GetTree().Quit(1); }
    }

    private static IEnumerable<string> Labels(Node node) => node.GetChildren(true).SelectMany(Labels).Concat(node is Label label ? [label.Text] : []);
}
