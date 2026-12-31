using Godot;
using System;
using System.Threading.Tasks;

public partial class CompanySwag : MiniGame, INameProvider
{
    [Export]
    private SwagCannon _swagCannon;

    // A scientist can hold a shirt and a hat.
    private const int MAX_SWAG_ITEMS = 2;

    private PackedScene _swagHatScene = GD.Load<PackedScene>("res://entities/swag_hat.tscn");
    private PackedScene _swagShirtScene = GD.Load<PackedScene>("res://entities/swag_shirt.tscn");
    private PackedScene _presentExplosionScene = GD.Load<PackedScene>("res://entities/present_explosion.tscn");
    private Scientist _cannonEmployee = null;
    private Scientist[] _runningEmployees = new Scientist[3];

    private void AwardPoints()
    {
        OTMLogger.Instance.Info(this, "Awarding points.");

        int totalSwagItems = 0;

        // Award points to runners.
        foreach (Scientist scientist in _runningEmployees)
        {
            int numSwagItems = GetNumSwagItems(scientist);
            totalSwagItems += numSwagItems;

            if (numSwagItems == 0)
            {
                scientist.HeldEmployeeData.MiniGamePointTracker += 4;
                DisplayPointAwardEffect(scientist, 4);
            }
            else if (numSwagItems == 1)
            {
                scientist.HeldEmployeeData.MiniGamePointTracker += 2;
                DisplayPointAwardEffect(scientist, 2);
            }
        }

        // Award points to cannon shooter.
        if (totalSwagItems > 0)
        {
            _cannonEmployee.HeldEmployeeData.MiniGamePointTracker += totalSwagItems;
            DisplayPointAwardEffect(_cannonEmployee, totalSwagItems);
        }
    }

    private int GetNumSwagItems(Scientist scientist)
    {
        int numSwagItems = 0;
        foreach (Node child in scientist.GetChildren())
        {
            if (child is HeldItem)
            {
                numSwagItems++;
            }
        }
        return numSwagItems;
    }

    private void FreeEmployees()
    {
        foreach (Scientist scientist in _runningEmployees)
        {
            foreach (Node child in scientist.GetChildren())
        {
            if (child is HeldItem item)
            {
                item.QueueFree();
            }
        }
        }
    }

    // The employee with the fewest stars plays alone against the other three.
    protected override EmployeeData[] OrderEmployeesForSlots(EmployeeData[] employees)
    {
        return FewestStarsFirst(employees);
    }

    public static string OTMGetName()
    {
        return "Company Swag";
    }

    protected override void OnGameMusicCallback(OtmAudioManager.MusicCallbackData data)
    {
        base.OnGameMusicCallback(data);

        if (data.Type == FMOD.Studio.EVENT_CALLBACK_TYPE.TIMELINE_BEAT)
        {
            if (_miniGameStarted && data.BeatBeat == 1)
            {
                AwardPoints();
            }
        }
        else if (data.Type == FMOD.Studio.EVENT_CALLBACK_TYPE.TIMELINE_MARKER)
        {
            if (data.MarkerName == "CountdownToFree")
            {
                this.DisplayCenterSceenTextOnBeats(new string[] {"Free", "In", "4", "3", "2", "1"}, new int[] {2, 2, 1, 1, 1, 1});
            }
            else if (data.MarkerName == "Free")
            {
                FreeEmployees();
            }
        }
    }

    public override async Task StartMiniGame()
    {
        _scientists[0].SetIgnoreInput(true);
        _scientists[0].SetMovementLocked(true);
        
        _cannonEmployee = _scientists[0];
        for (int i = 0; i < 3; i++)
        {
            _runningEmployees[i] = _scientists[i + 1];
        }

        await base.StartMiniGame();

        _swagCannon.SetInputDevice(_scientists[0].HeldEmployeeData.inputDevice);
    }

    private void OnSwagBoxEmployeeHit(Scientist scientist)
    {
        int numSwagItems = GetNumSwagItems(scientist);

        if (numSwagItems == 0)
        {
            HeldItem swagShirt = _swagShirtScene.Instantiate<HeldItem>();
            scientist.AddChild(swagShirt);
            SpawnPresentExplosion(scientist);
        }
        else if (numSwagItems == 1)
        {
            HeldItem swagHat = _swagHatScene.Instantiate<HeldItem>();
            scientist.AddChild(swagHat);
            SpawnPresentExplosion(scientist);
        }
    }

    // Confetti burst on a scientist who just received a swag item. Removes itself once the confetti has settled.
    private void SpawnPresentExplosion(Scientist scientist)
    {
        Node2D explosion = _presentExplosionScene.Instantiate<Node2D>();
        AddChild(explosion);
        explosion.GlobalPosition = scientist.Sprite.GlobalPosition;
        explosion.GetNode<CpuParticles2D>("Confetti").Finished += explosion.QueueFree;
    }

    public override void _Ready()
    {
        base._Ready();

        // Plays Improvement Plan's section of the music, which has two releases. Company Swag's own section (index 1) uses the
        // same audio but only has one, and its release marker is named "FreeEmployees" instead of "Free".
        SetGameMusicParameter("MiniGameIndex", 4.0f);

        // The runners are all up against the cannon, so they can bump into each other without being stunned.
        for (int i = 1; i < _scientists.Length; i++)
        {
            _scientists[i].StunTeam = 0;
        }

        _swagCannon.SwagBoxFired += (SwagBox swagBox) =>
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.Impact);
            swagBox.EmployeeHit += OnSwagBoxEmployeeHit;
            // Boxes pass through scientists who already have every swag item.
            swagBox.CanHitScientist = (Scientist scientist) => GetNumSwagItems(scientist) < MAX_SWAG_ITEMS;
        };
    }
}
