using Godot;
using Godot.Collections;

public partial class MailRoom : MiniGame, INameProvider
{
    // Comic popup over a hopper when a package lands in it: a green check for the right hopper, a red X for the wrong one.
    private const float RESULT_POPUP_SIZE = 0.6f;
    private const float RESULT_POPUP_OFFSET_Y = -40.0f;
    private const float RESULT_POPUP_HOLD_BEATS = 1.0f;
    private static readonly Color RESULT_POPUP_BURST_COLOR = new Color("ffd61f");

    [Export]
    private Array<Node2D> _leftPackageSpawnPositions;
    [Export]
    private Array<Node2D> _rightPackageSpawnPositions;
    [Export]
    private Area2D _leftRedHopper;
    [Export]
    private Node2D _leftRedHopperSuccessIndicatorPosition;
    [Export]
    private Area2D _leftBlueHopper;
    [Export]
    private Node2D _leftBlueHopperSuccessIndicatorPosition;
    [Export]
    private Area2D _rightBlueHopper;
    [Export]
    private Node2D _rightBlueHopperSuccessIndicatorPosition;
    [Export]
    private Area2D _rightRedHopper;
    [Export]
    private Node2D _rightRedHopperSuccessIndicatorPosition;
    // Each hopper's glow, which flashes when the right package lands in it.
    [Export]
    private HopperGlow _leftRedGlow;
    [Export]
    private HopperGlow _leftBlueGlow;
    [Export]
    private HopperGlow _rightBlueGlow;
    [Export]
    private HopperGlow _rightRedGlow;
    [Export]
    private StaticBody2D _centerColumn;
    [Export]
    private CollisionShape2D _centerShape;

    private PackedScene _redPackageScene = GD.Load<PackedScene>("res://entities/red_package.tscn");
    private PackedScene _bluePackageScene = GD.Load<PackedScene>("res://entities/blue_package.tscn");
    private Array<RigidBody2D> _redPackages = new Array<RigidBody2D>();
    private Array<RigidBody2D> _bluePackages = new Array<RigidBody2D>();
    private Texture2D _greenCheckTexture = GD.Load<Texture2D>("res://entities/green_check.svg");
    private Texture2D _redXTexture = GD.Load<Texture2D>("res://entities/red_x.svg");
    // Each hopper's current result popup, keyed by its indicator position, so a new one can replace it.
    private System.Collections.Generic.Dictionary<Node2D, ComicPopup> _resultPopups = new System.Collections.Generic.Dictionary<Node2D, ComicPopup>();
    private int _beatsPerPackageDrop = 4;
    private int _beatsUntilNextPackageDrop = 0;
    private Scientist[] _leftTeam;
    private Scientist[] _rightTeam;

    private void DropPackage(Array<Node2D> spawnPositions)
    {
        RigidBody2D package = null;
        if (GD.RandRange(0, 1) == 0)
        {
            OTMLogger.Instance.Info(this, "Dropping red package.");
            package = _redPackageScene.Instantiate<RigidBody2D>();
            _redPackages.Add(package);
        }
        else
        {
            OTMLogger.Instance.Info(this, "Dropping blue package.");
            package = _bluePackageScene.Instantiate<RigidBody2D>();
            _bluePackages.Add(package);
        }
        this.AddChild(package);
        Vector2 spawnPos = spawnPositions.PickRandom().GlobalPosition;
        package.GlobalPosition = spawnPos;
    }

    // Drops one package on each side.
    private void DropPackages()
    {
        DropPackage(_leftPackageSpawnPositions);
        DropPackage(_rightPackageSpawnPositions);
    }

    public override async System.Threading.Tasks.Task StartMiniGame()
    {
        await base.StartMiniGame();

        // Attract mode has no music, so the beats that drop packages never come. Drop them on a timer
        // instead, at the starting drop rate: right away, then every few beats.
        if (_attractMode)
        {
            DropPackages();
            Timer attractDropTimer = new Timer();
            attractDropTimer.WaitTime = OtmAudioManager.Instance.GetBeatTime() * (_beatsPerPackageDrop + 1);
            attractDropTimer.Timeout += DropPackages;
            AddChild(attractDropTimer);
            attractDropTimer.Start();
        }
    }

    private void SpawnGreenCheck(Node2D positionNode)
    {
        ShowResultPopup(positionNode, _greenCheckTexture);
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.GoodDing);
    }

    private void SpawnRedX(Node2D positionNode)
    {
        ShowResultPopup(positionNode, _redXTexture);
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.BadDing);
    }

    // Slams a comic-book popup with the check or X down over the hopper, then pops it away.
    private void ShowResultPopup(Node2D positionNode, Texture2D icon)
    {
        // Packages can land in the same hopper back to back, so replace the last popup rather than stacking them.
        if (_resultPopups.TryGetValue(positionNode, out ComicPopup previousPopup) && IsInstanceValid(previousPopup))
        {
            previousPopup.QueueFree();
        }

        _resultPopups[positionNode] = ComicPopup.Show(
            this,
            positionNode.GlobalPosition + new Vector2(0.0f, RESULT_POPUP_OFFSET_Y),
            icon,
            RESULT_POPUP_BURST_COLOR,
            RESULT_POPUP_SIZE,
            OtmAudioManager.Instance.GetBeatTime() * RESULT_POPUP_HOLD_BEATS);
    }

    // The employees with the most and fewest stars are on a team together.
    protected override EmployeeData[] OrderEmployeesForSlots(EmployeeData[] employees)
    {
        return BalancedTeams(employees);
    }

    // The tutorial shows two teammates.
    protected override EmployeeData[] GetFixedTutorialPlayers()
    {
        return GetTutorialTeam();
    }

    // The first two scientists play on the left, and the last two on the right.
    protected override int[][] GetTeams()
    {
        return new int[][] { new[] { 0, 1 }, new[] { 2, 3 } };
    }

    public static string OTMGetName()
    {
        return "Mail Room";
    }

    protected override void OnGameMusicCallback(OtmAudioManager.MusicCallbackData data)
    {
        base.OnGameMusicCallback(data);

        if (data.Type == FMOD.Studio.EVENT_CALLBACK_TYPE.TIMELINE_BEAT)
        {
            if (_miniGameStarted == false)
            {
                return;
            }

            if (_beatsUntilNextPackageDrop > 0)
            {
                _beatsUntilNextPackageDrop--;
            }
            else
            {
                _beatsUntilNextPackageDrop = _beatsPerPackageDrop;
                DropPackages();
            }
        }
        if (data.Type == FMOD.Studio.EVENT_CALLBACK_TYPE.TIMELINE_MARKER)
        {
            if (data.MarkerName == "IncreaseDropRate")
            {
                _beatsPerPackageDrop--;
            }
            else if (data.MarkerName == "WallDown")
            {
                _centerShape.Disabled = true;
                Tween fadeTween = CreateTween();
                fadeTween.TweenProperty(_centerColumn, "modulate", Colors.Transparent, OtmAudioManager.Instance.GetBeatTime());
            }
        }
    }

    private void OnLeftRedHopperBodyEntered(Node2D body)
    {
        if (body is RigidBody2D rb2d)
        {
            if (_redPackages.Contains(rb2d))
            {
                SpawnGreenCheck(_leftRedHopperSuccessIndicatorPosition);
                _leftRedGlow.Flash();
                foreach (Scientist scientist in _leftTeam)
                {
                    scientist.HeldEmployeeData.MiniGamePointTracker += 1;
                    DisplayPointAwardEffect(scientist, 1);
                }
                _redPackages.Remove(rb2d);
                rb2d.QueueFree();
            }
            else if (_bluePackages.Contains(rb2d))
            {
                SpawnRedX(_leftRedHopperSuccessIndicatorPosition);
                _bluePackages.Remove(rb2d);
                rb2d.QueueFree();
            }
        }
    }

    private void OnLeftBlueHopperBodyEntered(Node2D body)
    {
        if (body is RigidBody2D rb2d)
        {
            if (_bluePackages.Contains(rb2d))
            {
                SpawnGreenCheck(_leftBlueHopperSuccessIndicatorPosition);
                _leftBlueGlow.Flash();
                foreach (Scientist scientist in _leftTeam)
                {
                    scientist.HeldEmployeeData.MiniGamePointTracker += 1;
                    DisplayPointAwardEffect(scientist, 1);
                }
                _bluePackages.Remove(rb2d);
                rb2d.QueueFree();
            }
            else if (_redPackages.Contains(rb2d))
            {
                SpawnRedX(_leftBlueHopperSuccessIndicatorPosition);
                _redPackages.Remove(rb2d);
                rb2d.QueueFree();
            }
        }
    }

    private void OnRightBlueHopperBodyEntered(Node2D body)
    {
        if (body is RigidBody2D rb2d)
        {
            if (_bluePackages.Contains(rb2d))
            {
                SpawnGreenCheck(_rightBlueHopperSuccessIndicatorPosition);
                _rightBlueGlow.Flash();
                foreach (Scientist scientist in _rightTeam)
                {
                    scientist.HeldEmployeeData.MiniGamePointTracker += 1;
                    DisplayPointAwardEffect(scientist, 1);
                }
                _bluePackages.Remove(rb2d);
                rb2d.QueueFree();
            }
            else if (_redPackages.Contains(rb2d))
            {
                SpawnRedX(_rightBlueHopperSuccessIndicatorPosition);
                _redPackages.Remove(rb2d);
                rb2d.QueueFree();
            }
        }
    }

    private void OnRightRedHopperBodyEntered(Node2D body)
    {
        if (body is RigidBody2D rb2d)
        {
            if (_redPackages.Contains(rb2d))
            {
                SpawnGreenCheck(_rightRedHopperSuccessIndicatorPosition);
                _rightRedGlow.Flash();
                foreach (Scientist scientist in _rightTeam)
                {
                    scientist.HeldEmployeeData.MiniGamePointTracker += 1;
                    DisplayPointAwardEffect(scientist, 1);
                }
                _redPackages.Remove(rb2d);
                rb2d.QueueFree();
            }
            else if (_bluePackages.Contains(rb2d))
            {
                SpawnRedX(_rightRedHopperSuccessIndicatorPosition);
                _bluePackages.Remove(rb2d);
                rb2d.QueueFree();
            }
        }
    }

    public override void _Ready()
    {
        base._Ready();

        SetGameMusicParameter("MiniGameIndex", 6.0f);
        
        _leftTeam = new Scientist[]
        {
            _scientists[0],
            _scientists[1],
        };
        _rightTeam = new Scientist[]
        {
            _scientists[2],
            _scientists[3],
        };
        _leftRedHopper.BodyEntered += OnLeftRedHopperBodyEntered;
        _leftBlueHopper.BodyEntered += OnLeftBlueHopperBodyEntered;
        _rightBlueHopper.BodyEntered += OnRightBlueHopperBodyEntered;
        _rightRedHopper.BodyEntered += OnRightRedHopperBodyEntered;
    }
}
