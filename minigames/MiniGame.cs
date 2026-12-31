using FMOD;
using FMOD.Studio;
using Godot;
using Godot.Collections;
using System;
using System.Data.Common;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Serialization;

public abstract partial class MiniGame : Node2D
{
    // Stars for first place in a free-for-all mini-game. Each lower place gets one fewer.
    private const int FFA_FIRST_PLACE_STARS = 3;
    // Stars for each member of the winning side in a team mini-game. The losing side gets none.
    private const int TEAM_WIN_STARS = 2;

    [Export]
    protected Scientist[] _scientists = new Scientist[4];
    [Export]
    protected CenterScreenCountdown _countdownUI;
    [Export]
    protected MiniGameCamera _camera;
    [Export]
    private MiniGameTutorial _tutorial;
    [Export(PropertyHint.MultilineText)]
    private string _miniGameDescription;
    // Shown looping in the tutorial panel before the mini-game starts. Optional.
    [Export]
    private PackedScene _tutorialScene;
    // Typical length of this mini-game in seconds. Screen effects build up over this time, then hold at their peak.
    [Export]
    private float _averageGameTime = 60.0f;

    [Signal]
    public delegate void GameFinishedEventHandler();

    [Signal]
    private delegate void StartCountdownFinishedEventHandler();

    protected bool _miniGameStarted = false;
    // True when running as background footage on the attract screen.
    protected bool _attractMode = false;
    // True from the end of the countdown until the mini-game is removed, while it drives the screen effects' progress.
    private bool _trackingProgress = false;
    private ulong _progressStartMsec = 0;

    private PackedScene _playerControllerScene = GD.Load<PackedScene>("res://entities/scientist/PlayerController.tscn");
    private PackedScene _aiControllerScene = GD.Load<PackedScene>("res://entities/scientist/AIController.tscn");
    private static readonly PackedScene _pointAwardEffectScene = GD.Load<PackedScene>("res://entities/scientist/PointAwardEffect.tscn");
    
    private bool _debugIsAIEnabled = true;
    private NavDebugDraw _navDebugDraw = null;

    public NavGraph NavGraph { get; private set; }

    public Scientist[] Scientists => _scientists;

    /// <summary>
    /// How far through the mini-game's average length it is, in real time from the end of the countdown.
    /// 0 before the mini-game starts and 1 at the average game time. Keeps rising past 1 if the mini-game
    /// runs long, so clamp it when building something up to a peak.
    /// </summary>
    public float MiniGameProgress
    {
        get
        {
            if (_trackingProgress == false)
            {
                return 0.0f;
            }

            float elapsed = (OtmPauseMenu.UnpausedTicksMsec - _progressStartMsec) / 1000.0f;
            return elapsed / Mathf.Max(_averageGameTime, 0.001f);
        }
    }

    // Runs the mini-game as background footage on the attract screen: no music, tutorial, countdown or ending.
    // Must be called before the mini-game enters the tree, since _Ready sets music parameters.
    public void EnableAttractMode()
    {
        _attractMode = true;
    }

    public void InitializeMiniGame(MatchData matchData)
    {
        OTMLogger.Instance.Info(this, $"Initializing mini-game{(_attractMode ? " in attract mode" : "")}.");

        // Let dust particles land on the ground.
        GroundOccluders.AddToScene(this, this);

        // Attract mode doesn't follow the game music, and can't be paused.
        if (_attractMode == false)
        {
            OtmAudioManager.Instance.GameMusicCallback += OnGameMusicCallback;
            OtmPauseMenu.Instance.AllowPause(this);
        }

        if (matchData.Employees.Length != 4)
        {
            OTMLogger.Instance.Fatal(this, "Mini-game must be initialized with employee data array of size 4.");
            return;
        }

        // Initialize employees.
        EmployeeData[] slotEmployees = OrderEmployeesForSlots(matchData.Employees);
        for (int i = 0; i < 4; i++)
        {
            _scientists[i].InitializeScientist(slotEmployees[i], matchData.Modifiers, showName: false);
            _scientists[i].ProcessMode = ProcessModeEnum.Disabled;
        }

        // Build the AI navigation graph.
        // Use the smallest scientist, since Company Swag's cannon scientist is scaled up.
        NavGraph = NavGraph.Build(this, GetViewportRect(), _scientists.MinBy(s => s.GlobalTransform.Scale.Y));
        if (OS.IsDebugBuild())
        {
            _navDebugDraw = new NavDebugDraw();
            _navDebugDraw.Game = this;
            _navDebugDraw.ShowGraph = false;
            AddChild(_navDebugDraw);
        }
    }

    // This does not return when the tutorial ends, but rather as soon as it is ready for the jump to the countdown be hit.
    public async Task PlayTutorial()
    {
        float returnWaitTime = 0.0f;

        // Show the tutorial.
        string miniGameName = "";
        Type miniGameType = this.GetType();
        if (miniGameType.IsAssignableTo(typeof(INameProvider)))
        {
            miniGameName = miniGameType.GetMethod("OTMGetName", BindingFlags.Public | BindingFlags.Static).Invoke(null, null) as string;
        }
        float tutorialTime = OtmAudioManager.Instance.TimeUntilMiniGameCountdownStart();
        if (tutorialTime < MiniGameTutorial.MINIMUM_TIME)
        {
            tutorialTime = OtmAudioManager.Instance.TimeUntilMiniGameCountdownStart(true);
            returnWaitTime = MiniGameTutorial.MINIMUM_TIME;
        }
        // Mini-games with roles can choose who the tutorial shows, the same every loop. Otherwise it takes turns
        // showing every real player, falling back to everyone when there are no real players.
        EmployeeData[] tutorialEmployees = GetFixedTutorialPlayers();
        bool cycleTutorialPlayers = tutorialEmployees == null;
        if (tutorialEmployees == null)
        {
            tutorialEmployees = _scientists.Select(s => s.HeldEmployeeData).Where(e => IsRealPlayer(e)).ToArray();
            if (tutorialEmployees.Length == 0)
            {
                tutorialEmployees = _scientists.Select(s => s.HeldEmployeeData).ToArray();
            }
        }
        _tutorial.ShowTutorial(miniGameName, _miniGameDescription, _tutorialScene, tutorialEmployees, cycleTutorialPlayers, tutorialTime - OtmAudioManager.Instance.GetBeatTime());

        await this.WaitSeconds(returnWaitTime);
    }

    /// <summary>
    /// The players the tutorial's player scientists show, in order, the same every loop. Null (the default) has
    /// the tutorial take turns showing every real player instead. Override for mini-games with roles or teams,
    /// so the tutorial shows who will really play each part.
    /// </summary>
    protected virtual EmployeeData[] GetFixedTutorialPlayers()
    {
        return null;
    }

    public static bool IsRealPlayer(EmployeeData employee)
    {
        return employee.inputDevice != -2;
    }

    /// <summary>
    /// For tutorials that show teammates: the team from GetTeams with the most real players (the first such team
    /// on a tie), with its real players first, so the tutorial's first player scientist is a real player whenever
    /// there is one.
    /// </summary>
    protected EmployeeData[] GetTutorialTeam()
    {
        int[] team = GetTeams()
            .OrderByDescending(t => t.Count(index => IsRealPlayer(_scientists[index].HeldEmployeeData)))
            .First();
        return GetTutorialTeam(team);
    }

    /// <summary>For tutorials that show one team in particular, given as in GetTeams. Its real players come first.</summary>
    protected EmployeeData[] GetTutorialTeam(int[] team)
    {
        return team
            .Select(index => _scientists[index].HeldEmployeeData)
            .OrderByDescending(employee => IsRealPlayer(employee))
            .ToArray();
    }

    // In attract mode this starts right away instead of waiting for the countdown.
    public virtual async Task StartMiniGame()
    {
        if (_attractMode == false)
        {
            SetGameMusicParameter("BuildupIndex", 3.0f);
            await ToSignal(this, SignalName.StartCountdownFinished);
            SetGameMusicParameter("MiniGameInProgress", 1.0f);
            _trackingProgress = true;
            _progressStartMsec = OtmPauseMenu.UnpausedTicksMsec;
            OtmScreenEffects.Instance.MiniGameProgress = 0.0f;
        }

        OTMLogger.Instance.Info(this, "Starting mini-game.");

        for (int i = 0; i < 4; i++)
        {
            _scientists[i].Velocity = Vector2.Zero;
            _scientists[i].ProcessMode = ProcessModeEnum.Inherit;
        }
        _miniGameStarted = true;
    }

    // Background mini-games on the attract screen must not change the game music.
    protected void SetGameMusicParameter(string name, float value)
    {
        if (_attractMode)
        {
            return;
        }
        OtmAudioManager.Instance.GameMusicInstance.setParameterByName(name, value);
    }

    protected void DisplayPointAwardEffect(Scientist scientist, int numPoints)
    {
        DisplayPointAwardEffect(scientist, numPoints, scientist.HeldEmployeeData.EmpColor.PrimaryColor);
    }

    // For scientists without employee data, such as those in tutorial scenes.
    public static void DisplayPointAwardEffect(Scientist scientist, int numPoints, Color color)
    {
        PointAwardEffect effect = _pointAwardEffectScene.Instantiate<PointAwardEffect>();
        effect.SetNumPoints(numPoints);
        effect.SetColor(color);
        effect.SetRaise(scientist.NameHeight);
        scientist.AddChild(effect);
    }

    protected async void DisplayCenterSceenTextOnBeats(string[] textQueue, int[] numBeatsQueue)
    {
        BeatBreathing.Instance.StartCountdown(numBeatsQueue);

        // Allowing generic arrays to be passed in so we can copy them and not remove items from input reference arrays.
        Array<string> _centerScreenTextQueue = new Array<string>(textQueue);
        Array<int> _centerScreenTextNumBeatsQueue = new Array<int>(numBeatsQueue);

        while (_centerScreenTextQueue.Count > 0 && _centerScreenTextNumBeatsQueue.Count > 0)
        {
            string textToDisplay = _centerScreenTextQueue[0];
            _centerScreenTextQueue.RemoveAt(0);
            int numBeatsToDisplayFor = _centerScreenTextNumBeatsQueue[0];
            _centerScreenTextNumBeatsQueue.RemoveAt(0);
            _countdownUI.ShowText(textToDisplay, numBeatsToDisplayFor * OtmAudioManager.Instance.GetBeatTime());
            await this.WaitSeconds(OtmAudioManager.Instance.GetBeatTime() * numBeatsToDisplayFor);
        }
    }

    protected virtual void OnGameMusicCallback(OtmAudioManager.MusicCallbackData data)
    {
        if (data.Type == EVENT_CALLBACK_TYPE.TIMELINE_MARKER)
        {
            if (data.MarkerName == "MiniGameStartCountdown")
            {
                DisplayCenterSceenTextOnBeats(new string[] {"3", "2", "1", "Go!"}, new int[] {1, 1, 1, 1});
                // Fills the screen right as "Go!" appears.
                OtmDesktop.Instance?.ZoomIn(OtmAudioManager.Instance.GetBeatTime() * 3.0f);
                BeatBreathing.Instance.StartPulsing();
                ColorDrift.Instance.Active = true;
                LiquidWarp.Instance.Active = true;
            }
            else if (data.MarkerName.StartsWith("MG_"))
            {
                EmitSignal(SignalName.StartCountdownFinished);
            }
            else if (data.MarkerName == "MiniGameEndCountdown")
            {
                DisplayCenterSceenTextOnBeats(new string[] {"4", "3", "4", "3", "2", "1"}, new int[] {2, 2, 1, 1, 1, 1});
            }
            else if (data.MarkerName == "MiniGameEnd")
            {
                EndMiniGame();
            }
        }
    }

    private void EndMiniGame()
    {
        OtmAudioManager.Instance.GameMusicCallback -= OnGameMusicCallback;
        OtmPauseMenu.Instance.DisallowPause(this);
        SetGameMusicParameter("MiniGameInProgress", 0.0f);
        SetGameMusicParameter("BuildupIndex", 1.0f);
        AwardMiniGamePoints();
        OtmDesktop.Instance?.ZoomOut();
        EmitSignal("GameFinished");
    }

    /// <summary>
    /// Chooses which employee plays as each scientist in the scene, in the order of _scientists.
    /// Mini-games with roles or teams override this to choose who gets them. Keeps the match's order by default.
    /// </summary>
    protected virtual EmployeeData[] OrderEmployeesForSlots(EmployeeData[] employees)
    {
        return employees;
    }

    /// <summary>The employees from fewest stars to most. Employees with the same number of stars are in random order.</summary>
    protected static EmployeeData[] SortByStars(EmployeeData[] employees)
    {
        EmployeeData[] shuffled = (EmployeeData[])employees.Clone();
        Random.Shared.Shuffle(shuffled);
        // OrderBy keeps the shuffled order for ties.
        return shuffled.OrderBy(employee => employee.TotalPoints).ToArray();
    }

    /// <summary>For 3v1 mini-games: the employee with the fewest stars goes first, to play against the other three.</summary>
    protected static EmployeeData[] FewestStarsFirst(EmployeeData[] employees)
    {
        // TEMPORARY: AI can't play the solo roles yet (the cannon shooter in Company Swag, the joke teller in Unhinged
        // Coworker and the boss in Improvement Plan), so the real player with the fewest stars always gets them.
        // Once AI can play these roles, revert this to: return SortByStars(employees);
        // OrderByDescending keeps the star order among real players. With no real players (attract mode), nothing changes.
        return SortByStars(employees).OrderByDescending(employee => IsRealPlayer(employee)).ToArray();
    }

    /// <summary>
    /// For 2v2 mini-games, where the first two scientists are one team and the last two the other.
    /// The employees with the most and fewest stars are teamed up, against the other two.
    /// </summary>
    protected static EmployeeData[] BalancedTeams(EmployeeData[] employees)
    {
        EmployeeData[] sorted = SortByStars(employees);
        return new EmployeeData[] { sorted[3], sorted[0], sorted[1], sorted[2] };
    }

    /// <summary>
    /// The sides in a team mini-game, as indices into _scientists. Teammates must share the same score.
    /// Null for a free-for-all, where everyone is scored by their own place.
    /// </summary>
    protected virtual int[][] GetTeams()
    {
        return null;
    }

    // Called once when the mini-game is ending to set the amount of stars each employee should get.
    private void AwardMiniGamePoints()
    {
        int[][] teams = GetTeams();

        // The results screen shows these, so that points scored from here on can't make it disagree with the stars.
        foreach (Scientist scientist in _scientists)
        {
            scientist.HeldEmployeeData.LastMiniGameScore = scientist.HeldEmployeeData.MiniGamePointTracker;
        }

        if (teams == null)
        {
            AwardFreeForAllStars();
        }
        else
        {
            AwardTeamStars(teams);
        }
    }

    // Every member of the side with the higher score gets TEAM_WIN_STARS, and the other side gets none.
    // When the sides tie, everyone gets TEAM_WIN_STARS.
    private void AwardTeamStars(int[][] teams)
    {
        // Teammates share a score, so any of them gives the team's.
        int[] teamScores = teams.Select(team => team.Max(index => _scientists[index].HeldEmployeeData.MiniGamePointTracker)).ToArray();
        int bestScore = teamScores.Max();
        for (int t = 0; t < teams.Length; t++)
        {
            foreach (int index in teams[t])
            {
                _scientists[index].HeldEmployeeData.PointsToAwardFromLastMiniGame = teamScores[t] == bestScore ? TEAM_WIN_STARS : 0;
            }
        }
    }

    // First place gets FFA_FIRST_PLACE_STARS, and each lower place one fewer. Ties share a place, so if everyone
    // ties, everyone gets the most.
    private void AwardFreeForAllStars()
    {
        Scientist[] finishOrder = new Array<Scientist>(_scientists).OrderByDescending(p => p.HeldEmployeeData.MiniGamePointTracker).ToArray();
        int toAward = FFA_FIRST_PLACE_STARS;
        int i = 0;
        while (i < 4)
        {
            finishOrder[i].HeldEmployeeData.PointsToAwardFromLastMiniGame = toAward;

            int current = finishOrder[i].HeldEmployeeData.MiniGamePointTracker;
            while (i < 3 && finishOrder[i + 1].HeldEmployeeData.MiniGamePointTracker == current)
            {
                i++;
                finishOrder[i].HeldEmployeeData.PointsToAwardFromLastMiniGame = toAward;
            }

            i++;
            toAward--;
        }
    }

    // A debug option to take control of a scientist with the keyboard.
    // If a different scientist already uses the keyboard, its controller will be swapped with the target scientist.
    private void DebugTakeControlOfScientistWithKeyboard(int scientistInd)
    {
        OTMLogger.Instance.Debug(this, $"Taking control of scientist #{scientistInd + 1}");

        // The scientist we want to switch to.
        Scientist target = _scientists[scientistInd];
        ScientistController targetController = target.TryGetController();

        // The scientist currently using the keyboard, if one exists.
        Scientist currentScientist = null;
        PlayerController currentController = null;
        foreach (Scientist sc in _scientists)
        {
            ScientistController otherController = sc.TryGetController();
            if (otherController != targetController && otherController is PlayerController pc && pc.InputDevice == -1)
            {
                currentScientist = sc;
                currentController = pc;
            }
        }

        // A scientist is already using the keyboard.
        if (currentScientist != null && currentController != null)
        {
            // Our target is being controlled by something else. Give that thing control of the scientist we are leaving.
            if (targetController != null)
            {
                OTMLogger.Instance.Debug(this, $"Swapping controllers between existing keyboard user and scientist #{scientistInd + 1}.");
                targetController.Reparent(currentScientist, false);
            }

            currentController.Reparent(target, false);
        }
        // No one is using the keyboard. Replace our targets controller with a keyboard controller.
        else
        {
            OTMLogger.Instance.Debug(this, $"Replacing controller of #{scientistInd + 1} with keyboard controller.");
            target.RemoveChild(targetController);
            targetController.QueueFree();
            PlayerController newPC = _playerControllerScene.Instantiate<PlayerController>();
            newPC.InputDevice = -1;
            target.AddChild(newPC);
        }
    }

    private void DebugSetAIEnabled(bool enabled)
    {
        if (enabled)
        {
            OTMLogger.Instance.Debug(this, "Enabling ai.");
            foreach (Scientist scientist in _scientists)
            {
                ScientistController sc = scientist.TryGetController();
                if (sc == null)
                {
                    AIController aiController = _aiControllerScene.Instantiate<AIController>();
                    scientist.AddChild(aiController);
                }
            }
        }
        else
        {
            OTMLogger.Instance.Debug(this, "Disabling ai.");
            foreach (Scientist scientist in _scientists)
            {
                ScientistController sc = scientist.TryGetController();
                if (sc is AIController aiController)
                {
                    scientist.RemoveChild(aiController);
                    aiController.QueueFree();
                }
            }
        }
        _debugIsAIEnabled = enabled;
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        // Real time, so it keeps pace with the music-driven mini-game length through slow-motion zooms.
        // Time spent paused is left out, since the music is paused too.
        if (_trackingProgress)
        {
            OtmScreenEffects.Instance.MiniGameProgress = MiniGameProgress;
        }
    }

    public override void _ExitTree()
    {
        base._ExitTree();

        // Screen effects are kept going until now, so that players never see them switch off. The mini-game is only removed
        // once the screen is covered.
        StopScreenEffects();
        // In case the mini-game is removed before it ends normally, such as by leaving for the main menu.
        OtmAudioManager.Instance.GameMusicCallback -= OnGameMusicCallback;
        OtmPauseMenu.Instance.DisallowPause(this);
    }

    private void StopScreenEffects()
    {
        if (_attractMode == false)
        {
            BeatBreathing.Instance.StopPulsing();
            ColorDrift.Instance.Active = false;
            LiquidWarp.Instance.Active = false;
        }

        if (_trackingProgress == false)
        {
            return;
        }
        _trackingProgress = false;
        OtmScreenEffects.Instance.MiniGameProgress = 0.0f;
    }

    public override void _Input(InputEvent @event)
    {
        base._Input(@event);

        if (@event.IsPressed() == false || @event.IsEcho())
        {
            return;
        }

        if (@event is InputEventKey keyEvent)
        {
            if (OS.IsDebugBuild())
            {
                int scientistInd = -1;
                if (keyEvent.Keycode == Key.Key1)
                {
                    scientistInd = 0;
                }
                else if (keyEvent.Keycode == Key.Key2)
                {
                    scientistInd = 1;
                }
                else if (keyEvent.Keycode == Key.Key3)
                {
                    scientistInd = 2;
                }
                else if (keyEvent.Keycode == Key.Key4)
                {
                    scientistInd = 3;
                }
                else if (keyEvent.Keycode == Key.Key5)
                {
                    DebugSetAIEnabled(!_debugIsAIEnabled);
                }
                else if (keyEvent.Keycode == Key.Key6 && _navDebugDraw != null)
                {
                    _navDebugDraw.ShowGraph = !_navDebugDraw.ShowGraph;
                }
                else if (keyEvent.Keycode == Key.Key7 && _navDebugDraw != null)
                {
                    _navDebugDraw.ShowPaths = !_navDebugDraw.ShowPaths;
                }
                else if (keyEvent.Keycode == Key.Key8 && _camera != null)
                {
                    _camera.AddForce(0.3f);
                    OTMLogger.Instance.Debug(this, $"Added small camera shake. Force is now {_camera.ShakeForce:0.00}.");
                }
                else if (keyEvent.Keycode == Key.Key9 && _camera != null)
                {
                    _camera.AddForce(1.0f);
                    OTMLogger.Instance.Debug(this, $"Added full camera shake. Force is now {_camera.ShakeForce:0.00}.");
                }

                if (scientistInd != -1)
                {
                    DebugTakeControlOfScientistWithKeyboard(scientistInd);
                }
            }
        }
    }
}
