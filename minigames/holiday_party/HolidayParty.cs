using Godot;
using System;
using System.Threading.Tasks;
using Godot.Collections;
using System.Text.RegularExpressions;

public partial class HolidayParty : MiniGame, INameProvider
{
    // Round whose arrow pattern plays in attract mode. Round 1 mixes beats and half beats, so it looks lively.
    private const int ATTRACT_ARROW_ROUND = 1;
    private const int HIT_POINTS = 1;
    private const int PERFECT_HIT_POINTS = 2;
    // Comic popup under a scientist's feet on every hit: "GOOD!" for a regular hit, a larger "PERFECT!" for a perfect one.
    private const float GOOD_POPUP_SIZE = 0.45f;
    private const float PERFECT_POPUP_SIZE = 0.65f;
    private const float HIT_POPUP_OFFSET_Y = 60.0f;
    private const float HIT_POPUP_HOLD_BEATS = 0.5f;

    [Export]
    private HolidayPartyArrows[] _arrows = new HolidayPartyArrows[4];

    // Each scientist's current hit popup, so a new one can replace it.
    private ComicPopup[] _hitPopups = new ComicPopup[4];

    private void ShowHitPopup(int scientistIndex, bool isPerfect)
    {
        // Hits can come every half beat, so replace the last popup rather than stacking them.
        ComicPopup previousPopup = _hitPopups[scientistIndex];
        if (IsInstanceValid(previousPopup))
        {
            previousPopup.QueueFree();
        }

        Scientist scientist = _scientists[scientistIndex];
        _hitPopups[scientistIndex] = ComicPopup.Show(
            this,
            scientist.GlobalPosition + new Vector2(0.0f, HIT_POPUP_OFFSET_Y),
            isPerfect ? "PERFECT!" : "GOOD!",
            scientist.HeldEmployeeData.EmpColor.PrimaryColor,
            isPerfect ? PERFECT_POPUP_SIZE : GOOD_POPUP_SIZE,
            OtmAudioManager.Instance.GetBeatTime() * HIT_POPUP_HOLD_BEATS);
    }

    // Should be called 4-beats before the arrows should be hit.
    // Round should be 0-3;
    private Array<HolidayPartyArrowData> GenerateArrows(int round)
    {
        Array<HolidayPartyArrowData> data = new Array<HolidayPartyArrowData>();
        float targetTime = OtmAudioManager.Instance.GetBeatTime() * 4.0f;
        switch (round)
        {
            case 0:
                for (int i = 0; i < 16; i++)
                {
                    data.Add(new HolidayPartyArrowData(GetRandomArrowDirection(), targetTime));
                    targetTime += OtmAudioManager.Instance.GetBeatTime();
                }
                break;
            case 1:
                for (int i = 0; i < 4; i++)
                {
                    for (int a = 0; a < 2; a++)
                    {
                        data.Add(new HolidayPartyArrowData(GetRandomArrowDirection(), targetTime));
                        targetTime += OtmAudioManager.Instance.GetBeatTime();
                    }
                    for (int b = 0; b < 2; b++)
                    {
                        data.Add(new HolidayPartyArrowData(GetRandomArrowDirection(), targetTime));
                        targetTime += OtmAudioManager.Instance.GetBeatTime() * 0.5f;
                    }
                    data.Add(new HolidayPartyArrowData(GetRandomArrowDirection(), targetTime));
                    targetTime += OtmAudioManager.Instance.GetBeatTime();
                }
                break;
            case 2:
                for (int i = 0; i < 2; i++)
                {
                    for (int a = 0; a < 2; a++)
                    {
                        data.Add(new HolidayPartyArrowData(GetRandomArrowDirection(), targetTime));
                        targetTime += OtmAudioManager.Instance.GetBeatTime();
                    }
                    for (int b = 0; b < 2; b++)
                    {
                        data.Add(new HolidayPartyArrowData(GetRandomArrowDirection(), targetTime));
                        targetTime += OtmAudioManager.Instance.GetBeatTime() * 0.5f;
                    }
                    data.Add(new HolidayPartyArrowData(GetRandomArrowDirection(), targetTime));
                    targetTime += OtmAudioManager.Instance.GetBeatTime();

                    for (int a = 0; a < 2; a++)
                    {
                        data.Add(new HolidayPartyArrowData(GetRandomArrowDirection(), targetTime));
                        targetTime += OtmAudioManager.Instance.GetBeatTime();
                    }
                    for (int b = 0; b < 4; b++)
                    {
                        data.Add(new HolidayPartyArrowData(GetRandomArrowDirection(), targetTime));
                        targetTime += OtmAudioManager.Instance.GetBeatTime() * 0.5f;
                    }
                }
                break;
            case 3:
                for (int i = 0; i < 2; i++)
                {
                    for (int a = 0; a < 2; a++)
                    {
                        data.Add(new HolidayPartyArrowData(GetRandomArrowDirection(), targetTime));
                        targetTime += OtmAudioManager.Instance.GetBeatTime();
                    }
                    for (int b = 0; b < 4; b++)
                    {
                        data.Add(new HolidayPartyArrowData(GetRandomArrowDirection(), targetTime));
                        targetTime += OtmAudioManager.Instance.GetBeatTime() * 0.5f;
                    }
                }
                for (int f = 0; f < 16; f++)
                {
                    data.Add(new HolidayPartyArrowData(GetRandomArrowDirection(), targetTime));
                    targetTime += OtmAudioManager.Instance.GetBeatTime() * 0.5f;
                }
                break;
        }
        return data;
    }

    private void InitializeArrowsForRound(int round)
    {
        Array<HolidayPartyArrowData> arrows = GenerateArrows(round);
        for (int i = 0; i < _arrows.Length; i++)
        {
            // Each player's falling arrows are drawn in the colour of the scientist they control.
            _arrows[i].AddArrows(arrows, _scientists[i].HeldEmployeeData.EmpColor.PrimaryColor);
        }
    }

    private Vector2I GetRandomArrowDirection()
    {
        switch (GD.RandRange(0, 3))
        {
            case 0:
                return new Vector2I(-1, 0);
            case 1:
                return new Vector2I(1, 0);
            case 2:
                return new Vector2I(0, -1);
            case 3:
                return new Vector2I(0, 1);
            default:
                return new Vector2I(-1, 0);
        }
    }

    public static string OTMGetName()
    {
        return "Holiday Party";
    }

    protected override void OnGameMusicCallback(OtmAudioManager.MusicCallbackData data)
    {
        base.OnGameMusicCallback(data);

        if (data.Type == FMOD.Studio.EVENT_CALLBACK_TYPE.TIMELINE_MARKER)
        {
            if (data.MarkerName == "MiniGameStartCountdown")
            {
                InitializeArrowsForRound(0);
            }
            else if (data.MarkerName == "InitializeRound1")
            {
                InitializeArrowsForRound(1);
            }
            else if (data.MarkerName == "InitializeRound2")
            {
                InitializeArrowsForRound(2);
            }
            else if (data.MarkerName == "InitializeRound3")
            {
                InitializeArrowsForRound(3);
            }
        }
    }

    public override async Task StartMiniGame()
    {
        for (int i = 0; i < 4; i++)
        {
            _scientists[i].SetIgnoreInput(true);
            _scientists[i].SetMovementLocked(true);
            _arrows[i].SetInputDevice(_scientists[i].HeldEmployeeData.inputDevice);
        }

        await base.StartMiniGame();

        // Attract mode has no music, so the timeline markers that send each round never fire.
        // Send one round of arrows up front instead; it lasts about as long as the attract footage.
        if (_attractMode)
        {
            InitializeArrowsForRound(ATTRACT_ARROW_ROUND);
        }
    }

    public override void _Ready()
    {
        base._Ready();

        SetGameMusicParameter("MiniGameIndex", 3.0f);

        for (int i = 0; i < _arrows.Length; i++)
        {
            int capturedIndex = i;
            _arrows[i].ArrowHit += (bool isPerfect) =>
            {
                int points = isPerfect ? PERFECT_HIT_POINTS : HIT_POINTS;
                _scientists[capturedIndex].HeldEmployeeData.MiniGamePointTracker += points;
                DisplayPointAwardEffect(_scientists[capturedIndex], points);
                ShowHitPopup(capturedIndex, isPerfect);
            };
        }
    }
}
