using Godot;
using System;
using Godot.Collections;
using System.Linq;
using System.Reflection.Metadata;
using System.Threading.Tasks;

public partial class FridayLayoffs : MiniGame, INameProvider
{
    private const double HAND_OFF_COOLDOWN = 0.25;
    // How fast whoever has the pink slip runs compared to everyone else.
    private const float HOLDER_SPEED_FACTOR = 1.1f;
    // Everyone without the pink slip is on this team, so they can bump into each other without being stunned.
    private const int NON_HOLDER_STUN_TEAM = 0;
    // "FIRED!" popup.
    private const float FIRED_POPUP_SIZE = 1.0f;
    private const float FIRED_POPUP_OFFSET_Y = -60.0f;
    private const float FIRED_IMPACT_SHAKE = 0.6f;
    private const float FIRED_IMPACT_RGB_SPLIT = 1.5f;
    private const float FIRED_IMPACT_RGB_SPLIT_DURATION = 0.4f;

    private PackedScene _pinkSlipScene = GD.Load<PackedScene>("res://entities/pink_slip.tscn");
    private Array<Scientist> _remainingScientists;
    private HeldItem _pinkSlip = null;
    private Scientist _pinkSlipHolder = null;
    private Scientist _pinkSlipHandoffTarget = null;
    private double _handoffCooldown = HAND_OFF_COOLDOWN;
    private bool _canHandoffPinkSlip = true;

    public override async Task StartMiniGame()
    {
        await base.StartMiniGame();

        // Give initial pink slip.
        Scientist initialPinkSlipHolder = GetNextPinkSlipScientist();
        GiveNewPinkSlipToScientist(initialPinkSlipHolder);
    }

    protected override void OnGameMusicCallback(OtmAudioManager.MusicCallbackData data)
    {
        base.OnGameMusicCallback(data);

        if (data.Type == FMOD.Studio.EVENT_CALLBACK_TYPE.TIMELINE_MARKER)
        {
            if (data.MarkerName == "CountdownToLayoff")
            {
                this.DisplayCenterSceenTextOnBeats(new string[] {"Layoff", "In", "4", "3", "2", "1"}, new int[] {2, 2, 1, 1, 1, 1});
            }
            else if (data.MarkerName == "Layoff")
            {
                HandleFiring();
            }
        }
    }

    private async void HandleFiring()
    {
        _pinkSlipHandoffTarget = null;
        _canHandoffPinkSlip = false;

        // Zoom in on employee getting fired. The camera also slows time.
        _camera.ZoomIn(_pinkSlipHolder, OtmAudioManager.Instance.GetBeatTime() * 2.0f);

        await this.WaitSeconds(OtmAudioManager.Instance.GetBeatTime() * 2.0f, ignoreTimeScale: true);

        // Fire employee.
        FirePinkSlipHolder();
        await this.WaitSeconds(OtmAudioManager.Instance.GetBeatTime() * 2.0f, ignoreTimeScale: true);

        // Give points to remaining employees.
        AwardPoints();
        if (_remainingScientists.Count > 1)
        {
            // Zoom in on next holder.
            Scientist nextHolder = GetNextPinkSlipScientist();
            _camera.SwitchTarget(nextHolder, OtmAudioManager.Instance.GetBeatTime() * 2.0f);
            await this.WaitSeconds(OtmAudioManager.Instance.GetBeatTime() * 2.0f, ignoreTimeScale: true);

            // Give new holder pink slip.
            GiveNewPinkSlipToScientist(nextHolder);
            await this.WaitSeconds(OtmAudioManager.Instance.GetBeatTime() * 2.0f, ignoreTimeScale: true);

            _camera.ZoomOut(OtmAudioManager.Instance.GetBeatTime());
            _canHandoffPinkSlip = true;
        }
        else
        {
            _camera.ZoomOut(OtmAudioManager.Instance.GetBeatTime());
            await this.WaitSeconds(OtmAudioManager.Instance.GetBeatTime() * 4.0f, ignoreTimeScale: true);
        }
    }

    private Scientist GetNextPinkSlipScientist()
    {
        // The remaining scientist with the most stars. Ties are broken at random.
        int mostStars = _remainingScientists.Max(scientist => scientist.HeldEmployeeData.TotalPoints);
        Scientist[] mostStarred = _remainingScientists.Where(scientist => scientist.HeldEmployeeData.TotalPoints == mostStars).ToArray();
        return new Array<Scientist>(mostStarred).PickRandom();
    }

    private void GiveNewPinkSlipToScientist(Scientist scientist)
    {
        if (_pinkSlipHolder != null)
        {
            OTMLogger.Instance.Error(this, "Attempting to give new scientist pink slip, but a scientist is already holding a pink slip.");
        }
        if (_pinkSlip != null)
        {
            OTMLogger.Instance.Error(this, "Attempting to give new scientist pink slip, but a pink slip instance already exists.");
            return;
        }

        OTMLogger.Instance.Info(this, "Giving pink slip to new scientist.");

        // Use the scientist given, since a tie for the most stars is picked at random each time.
        SetPinkSlipHolder(scientist);

        // Create the pink slip.
        _pinkSlip = _pinkSlipScene.Instantiate<HeldItem>();
        _pinkSlipHolder.AddChild(_pinkSlip);
    }

    // Only the holder gets the extra speed, stuns whoever they bump into, and can't be stunned. Null for nobody.
    private void SetPinkSlipHolder(Scientist scientist)
    {
        if (_pinkSlipHolder != null)
        {
            _pinkSlipHolder.SpeedFactor = 1.0f;
            _pinkSlipHolder.CanBeStunned = true;
            _pinkSlipHolder.StunTeam = NON_HOLDER_STUN_TEAM;
        }
        _pinkSlipHolder = scientist;
        if (_pinkSlipHolder != null)
        {
            _pinkSlipHolder.SpeedFactor = HOLDER_SPEED_FACTOR;
            _pinkSlipHolder.CanBeStunned = false;
            _pinkSlipHolder.StunTeam = null;
        }
    }

    private void FirePinkSlipHolder()
    {
        if (_pinkSlipHolder != null)
        {
            OTMLogger.Instance.Info(this, "Firing pink slip holder.");

            ShowFiredLabel(_pinkSlipHolder);

            _remainingScientists.Remove(_pinkSlipHolder);
            // Do not destroy the scientist, as we will need the object later.
            _pinkSlipHolder.Visible = false;
            _pinkSlipHolder.ProcessMode = ProcessModeEnum.Disabled;
            SetPinkSlipHolder(null);
            _pinkSlip = null;
        }
        else
        {
            OTMLogger.Instance.Error(this, "Attempting to fire pink slip holder but pink slip holder is null.");
            return;
        }
    }

    // Slams a comic-book "FIRED!" popup down over the scientist, then pops it away.
    private void ShowFiredLabel(Scientist scientist)
    {
        // The whole popup fits in the two beats before points are awarded.
        float holdDuration = OtmAudioManager.Instance.GetBeatTime() * 2.0f - ComicPopup.ANIMATION_DURATION;

        // Added to the mini-game rather than the scientist, since the scientist is hidden when fired.
        ComicPopup.Show(
            this,
            scientist.GlobalPosition + new Vector2(0.0f, FIRED_POPUP_OFFSET_Y),
            "FIRED!",
            scientist.HeldEmployeeData.EmpColor.PrimaryColor,
            FIRED_POPUP_SIZE,
            holdDuration,
            () =>
            {
                OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.Impact);
                // Shake the screen as it lands.
                _camera.AddForce(FIRED_IMPACT_SHAKE);
                OtmScreenEffects.Instance.PulseRgbSplit(FIRED_IMPACT_RGB_SPLIT, FIRED_IMPACT_RGB_SPLIT_DURATION);
            });
    }

    private void AwardPoints()
    {
        foreach (Scientist scientist in _remainingScientists)
        {
            scientist.HeldEmployeeData.MiniGamePointTracker++;
        }
    }

    private void HandleScientistCollision(Scientist s1, Scientist s2)
    {
        if (_canHandoffPinkSlip == false)
        {
            return;
        }

        if (s1 == _pinkSlipHolder)
        {
            _pinkSlipHandoffTarget = s2;
        }
        else if (s2 == _pinkSlipHolder)
        {
            _pinkSlipHandoffTarget = s1;
        }
    }

    public static string OTMGetName()
    {
        return "Friday Layoffs";
    }

    public override void _Ready()
    {
        base._Ready();

        SetGameMusicParameter("MiniGameIndex", 2.0f);

        _remainingScientists = new Array<Scientist>(_scientists);
        // TODO: Listen for collisions between scientists.
        foreach (Scientist scientist in _remainingScientists)
        {
            scientist.StunTeam = NON_HOLDER_STUN_TEAM;
            scientist.ScientistCollided += (Scientist other) =>
            {
                HandleScientistCollision(scientist, other);
            };
        }
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        if (_miniGameStarted == false)
        {
            return;
        }

        // Handoff if necessary.
        _handoffCooldown -= delta;
        if (_pinkSlipHandoffTarget != null)
        {
            if (_handoffCooldown <= 0.0)
            {
                _pinkSlip.Reparent(_pinkSlipHandoffTarget);
                SetPinkSlipHolder(_pinkSlipHandoffTarget);
                _handoffCooldown = HAND_OFF_COOLDOWN;
            }
            _pinkSlipHandoffTarget = null;
        }
    }
}
