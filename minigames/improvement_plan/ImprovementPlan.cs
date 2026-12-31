using Godot;
using System;
using System.Reflection.Metadata;

public partial class ImprovementPlan : MiniGame, INameProvider
{
    // Where swear words fly from, relative to the scientist's feet (just above their head).
    private const float SWEAR_EFFECT_OFFSET_Y = -110.0f;
    // Seconds between swear words while caged. More often than the default, since being caged is infuriating.
    private const float CAGED_SWEAR_INTERVAL = 0.6f;
    // How fast the boss runs compared to everyone else.
    private const float BOSS_SPEED_FACTOR = 1.1f;

    private PackedScene _pipCageScene = GD.Load<PackedScene>("res://entities/pip_cage.tscn");
    private Scientist _bossEmployee;
    private Scientist[] _nonBossEmployees = new Scientist[3];

    private void AwardPoints()
    {
        OTMLogger.Instance.Info(this, "Awarding points.");

        int numEmployeesPipd = 0;

        // Award the non-boss employees who aren't pipd.
        foreach (Scientist scientist in _nonBossEmployees)
        {
            bool isPipd = false;
            foreach (Node child in scientist.GetChildren())
            {
                if (child is HeldItem)
                {
                    isPipd = true;
                    numEmployeesPipd++;
                    break;
                }
            }

            if (isPipd == false)
            {
                scientist.HeldEmployeeData.MiniGamePointTracker += 2;
                DisplayPointAwardEffect(scientist, 2);
            }
        }

        // Award the boss for each pipd employee.
        if (numEmployeesPipd > 0)
        {
            _bossEmployee.HeldEmployeeData.MiniGamePointTracker += numEmployeesPipd;
            DisplayPointAwardEffect(_bossEmployee, numEmployeesPipd);
        }
    }

    private void FreeEmployees()
    {
        foreach (Scientist scientist in _nonBossEmployees)
        {
            // Everyone let out of a cage comes out stunned.
            if (TryUnpipEmployee(scientist))
            {
                scientist.Stun();
            }
        }
    }

    private bool TryPipEmployee(Scientist scientist)
    {
        // Ensure this employee isn't already pip'd.
        foreach (Node child in scientist.GetChildren())
        {
            if (child is HeldItem)
            {
                return false;
            }
        }

        HeldItem pipCage = _pipCageScene.Instantiate<HeldItem>();
        scientist.AddChild(pipCage);
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.Shackle);
        scientist.SetIgnoreInput(true);
        // Caged scientists are out of play, so they can't stun or be stunned.
        scientist.CanBeStunned = false;
        scientist.CanStunOthers = false;

        // The caged scientist swears until they're freed.
        SwearEffect swearEffect = new SwearEffect();
        swearEffect.TrickleInterval = CAGED_SWEAR_INTERVAL;
        swearEffect.Position = new Vector2(0.0f, SWEAR_EFFECT_OFFSET_Y);
        scientist.AddChild(swearEffect);
        return true;
    }

    private bool TryUnpipEmployee(Scientist scientist)
    {
        foreach (Node child in scientist.GetChildren())
        {
            if (child is SwearEffect swearEffect)
            {
                swearEffect.Stop();
            }
        }

        foreach (Node child in scientist.GetChildren())
        {
            if (child is HeldItem heldItem)
            {
                heldItem.QueueFree();
                scientist.SetIgnoreInput(false);
                scientist.CanBeStunned = true;
                scientist.CanStunOthers = true;
                return true;
            }
        }
        return false;
    }

    // The employee with the fewest stars plays alone against the other three.
    protected override EmployeeData[] OrderEmployeesForSlots(EmployeeData[] employees)
    {
        return FewestStarsFirst(employees);
    }

    public static string OTMGetName()
    {
        return "Improvement Plan";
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
        if (data.Type == FMOD.Studio.EVENT_CALLBACK_TYPE.TIMELINE_MARKER)
        {
            if (data.MarkerName == "CountdownToFree")
            {
                DisplayCenterSceenTextOnBeats(new string[] {"Free", "In", "4", "3", "2", "1"}, new int[] {2, 2, 1, 1, 1, 1});
            }
            else if (data.MarkerName == "Free")
            {
                FreeEmployees();
            }
        }
    }

    private void OnBossScientistCollided(Scientist otherScientist)
    {
        TryPipEmployee(otherScientist);
    }

    private void OnNonBossScientistCollided(Scientist thisScientist, Scientist otherScientist)
    {
        if (otherScientist == _bossEmployee)
        {
            TryPipEmployee(thisScientist);
        }
    }

    public override void _Ready()
    {
        base._Ready();

        SetGameMusicParameter("MiniGameIndex", 4.0f);

        _bossEmployee = _scientists[0];
        // Single out the boss, since everyone else is running from them.
        _bossEmployee.SetSingledOut(true);
        // The boss cages people instead of stunning them.
        _bossEmployee.CanBeStunned = false;
        _bossEmployee.CanStunOthers = false;
        _bossEmployee.SpeedFactor = BOSS_SPEED_FACTOR;
        for (int i = 0; i < 3; i++)
        {
            _nonBossEmployees[i] = _scientists[i + 1];
            // Everyone running from the boss can bump into each other without being stunned.
            _nonBossEmployees[i].StunTeam = 0;
        }

        _bossEmployee.ScientistCollided += OnBossScientistCollided;
        foreach (Scientist scientist in _nonBossEmployees)
        {
            scientist.ScientistCollided += (otherScientist) => { OnNonBossScientistCollided(scientist, otherScientist); };
        }
    }
}
