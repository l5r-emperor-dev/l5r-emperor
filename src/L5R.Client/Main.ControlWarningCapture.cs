using Godot;
using L5R.Core;

namespace L5R.Client;

public partial class Main
{
    // Native check for issue #1726, on Mendon's own case: The Shadow Dragon targets Shinjo Min-Hee (Loyal, Unicorn). Go back sends nothing and keeps the draft; Continue plays the action, which gives her
    // Shadowlands and leaves her with her controller. A target who can be taken is not asked about.
    private bool _controlWarningStarted;

    private void ProcessControlWarningCapture(double delta)
    {
        _captureClock += delta; if (_controlWarningStarted || _captureClock < 1.5) return;
        _controlWarningStarted = true; _ = CheckControlWarning();
    }

    private async Task CheckControlWarning()
    {
        try
        {
            CardInstance dragon = null!, minHee = null!, plain = null!;
            async Task Draft(string targetId)
            {
                var option = Actions.First(a => a.Enabled && a.Command?.AbilityId == EmperorMechBAbilities.ShadowDragonTake && a.CardId == dragon.Id);
                Choose(option); await EventFrames(3); ChooseTarget(targetId); await EventFrames(3);
            }
            Task Commit() => SupportClick(StabilizationButtons(_decisionActions).Single(b => b.Name == "CommitAction"));
            await LoadDirectPlay(s =>
            {
                BattleSetup(s); s.PriorityPlayerId = 0;
                var province = s.CurrentBattleProvince;
                dragon = SupportFixtureCard(s, 6653, 0, Zone.Battlefield, province);
                minHee = SupportFixtureCard(s, "oracle-l5r-9863", 1, Zone.Battlefield, province);
                plain = SupportFixtureCard(s, "training-crane-samurai", 1, Zone.Battlefield, province);
            });
            var version = View.Version;
            await Draft(minHee.Id); await Commit(); await EventFrames(8);
            var dialog = OpenConfirmDialog(); SupportRequire(dialog is not null, "Targeting Shinjo Min-Hee must ask first");
            SupportRequire(dialog!.DialogText.Contains("Shinjo Min-Hee is Loyal to the Unicorn Clan") && dialog.GetOkButton().Text == "Continue" && dialog.GetCancelButton().Text == "Go back", "The words: " + dialog.DialogText);
            await SupportCapture("-1-asked");
            dialog.GetCancelButton().EmitSignal(BaseButton.SignalName.Pressed); await EventFrames(8);
            SupportRequire(OpenConfirmDialog() is null && View.Version == version && _chosen is not null, "Go back sends nothing and keeps the draft open");
            await Commit(); await EventFrames(8);
            dialog = OpenConfirmDialog(); SupportRequire(dialog is not null, "It is asked again");
            dialog!.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed); await WaitDecisionPresentation(); await EventFrames(10);
            SupportRequire(View.Version > version && FindCard(minHee.Id) is { OwnerId: 1 } after && after.GrantedKeywords?.Any(k => k.Keyword == "Shadowlands") == true, "Continue plays the action: Shadowlands given, control unchanged");
            await SupportCapture("-2-continued");

            await LoadDirectPlay(s =>
            {
                BattleSetup(s); s.PriorityPlayerId = 0;
                dragon = SupportFixtureCard(s, 6653, 0, Zone.Battlefield, s.CurrentBattleProvince);
                plain = SupportFixtureCard(s, "training-crane-samurai", 1, Zone.Battlefield, s.CurrentBattleProvince);
            });
            version = View.Version;
            await Draft(plain.Id); await Commit(); await WaitDecisionPresentation(); await EventFrames(10);
            SupportRequire(OpenConfirmDialog() is null && View.Version > version && FindCard(plain.Id)?.OwnerId == 0, "A target who can be taken is taken without a question");

            // Unique: the player's own Shadow Dragon stops them taking the enemy's.
            CardInstance rival = null!;
            await LoadDirectPlay(s =>
            {
                BattleSetup(s); s.PriorityPlayerId = 0;
                dragon = SupportFixtureCard(s, 6653, 0, Zone.Battlefield, s.CurrentBattleProvince);
                rival = SupportFixtureCard(s, 6653, 1, Zone.Battlefield, s.CurrentBattleProvince);
            });
            version = View.Version;
            await Draft(rival.Id); await Commit(); await EventFrames(8);
            dialog = OpenConfirmDialog(); SupportRequire(dialog?.DialogText.Contains("Shadow Dragon is Unique, and you already control a copy") == true && View.Version == version, "A second copy of a Unique Personality must ask first: " + dialog?.DialogText);
            await SupportCapture("-3-unique");

            dialog!.GetCancelButton().EmitSignal(BaseButton.SignalName.Pressed); await EventFrames(8);
            // Issue #1796, Mendon's case: Moto House Guard on a unit that attacked in a battle that resolved. The status is on his card; the question comes first; Continue leaves him home.
            CardInstance hero = null!, guard = null!, enemy = null!;
            await LoadDirectPlay(s =>
            {
                BattleSetup(s); s.PriorityPlayerId = 0; s.ActivePlayerId = 0;
                hero = SupportFixtureCard(s, "training-crane-samurai", 0, Zone.Home); hero.FoughtThisAttackPhase = true;
                guard = SupportFixtureCard(s, CardCatalog.Cards.Values.Single(c => c.Abilities?.Contains("moto-house-guard-attack") == true).Id, 0, Zone.Attached); guard.AttachedTo = hero.Id;
                SupportFixtureCard(s, "training-crane-samurai", 0, Zone.Battlefield, s.CurrentBattleProvince);
                enemy = SupportFixtureCard(s, "training-crane-samurai", 1, Zone.Battlefield, s.CurrentBattleProvince);
            });
            await EventFrames(10); await SupportCapture("-4-second-battle-token");
            SupportRequire(FindCard(hero.Id)?.Restrictions?.Any(r => r.Kind == SecondBattle.StatusKind) == true, "The status is public");
            var battleToken = _tiles.Single(t => t.Card.Id == hero.Id).BattleToken; SupportRequire(battleToken is not null && _tiles.Count(t => t.BattleToken is not null) == 1, "Only the marked unit wears the token"); // issue #1800
            var tokenPoint = battleToken!.CenterOnViewport(); ReadingTooltip.LastText = null; PushCaptureMouse(new InputEventMouseMotion { Position = tokenPoint, GlobalPosition = tokenPoint });
            await ToSignal(GetTree().CreateTimer(1), SceneTreeTimer.SignalName.Timeout);
            SupportRequire(ReadingTooltip.LastText?.Contains("involved in the resolution of a battle as an attacker and may not move or be assigned to other battlefields") == true, "Pointing at the token explains it: " + ReadingTooltip.LastText);
            await EventFrames(4); GetViewport().GetTexture().GetImage().SavePng(Path.ChangeExtension(_capturePath, null) + "-4b-second-battle-hover.png"); // SupportCapture takes the hover away
            version = View.Version;
            Choose(Actions.First(a => a.Enabled && a.Command?.AbilityId == "moto-house-guard-attack")); await EventFrames(3); ChooseTarget(enemy.Id); await EventFrames(3);
            await Commit(); await EventFrames(8);
            dialog = OpenConfirmDialog(); SupportRequire(dialog is { Title: "This unit will not move" } && dialog.DialogText.Contains("Second-Battle Rule") && View.Version == version, "A unit that may not move must ask first: " + dialog?.DialogText);
            await SupportCapture("-5-second-battle-asked");
            dialog!.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed); await WaitDecisionPresentation(); await EventFrames(10);
            SupportRequire(View.Version > version && FindCard(hero.Id)?.Zone == Zone.Home && FindCard(enemy.Id)?.Zone == Zone.Battlefield, "Continue uses the action; he stays home and makes no Ranged Attack");
            GD.Print("CONTROL_WARNING_PASS: Loyal target asked about first; Go back keeps the draft; Continue plays the other effects; no question for a target who changes control");
            GetTree().Quit(0);
        }
        catch (Exception e) { GD.PushError(e.ToString()); GetTree().Quit(1); }
    }
}
