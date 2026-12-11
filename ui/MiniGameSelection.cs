using Godot;
using System;
using Godot.Collections;
using System.Reflection;
using System.Threading.Tasks;

public partial class MiniGameSelection : Control
{
    [Export] private Array<Array<PackedScene>> _ffaMiniGameScenes = new Array<Array<PackedScene>>();
    [Export] private Array<Array<PackedScene>> _2v2MiniGameScenes = new Array<Array<PackedScene>>();
    [Export] private Array<Array<PackedScene>> _3v1MiniGameScenes = new Array<Array<PackedScene>>();
    [Export] private Array<Array<PackedScene>> _teamMiniGameScenes = new Array<Array<PackedScene>>();
    [Export] private GridContainer _miniGameContainer;
    // This curve determines that amount of time we should wait for our next selection based on how far through selection we are.
    [Export] private Curve _selectionHoldTime;

    // This is the number of mini-games that will be highlighted while rolling a selection.
    private const int NUM_SELECTION_HIGHLIGHTS = 20;

    private Array<Array<PackedScene>> _miniGames = new Array<Array<PackedScene>>();
    private Array<Array<PackedScene>> _miniGameOrder = new Array<Array<PackedScene>>();
    private Array<Label> _miniGameLabels = new Array<Label>();
    private Label _highlightedLabel = null;

    // Every mini-game across all categories, each as an array of its map variants.
    // Built from the exported lists directly, so it also works on an instance that never entered the tree.
    public Array<Array<PackedScene>> AllMiniGameScenes
    {
        get
        {
            Array<Array<PackedScene>> allScenes = new Array<Array<PackedScene>>();
            allScenes.AddRange(_ffaMiniGameScenes);
            allScenes.AddRange(_2v2MiniGameScenes);
            allScenes.AddRange(_3v1MiniGameScenes);
            allScenes.AddRange(_teamMiniGameScenes);
            return allScenes;
        }
    }

    public async Task<PackedScene> SelectMiniGame()
    {
        OTMLogger.Instance.Info(this, "Selecting mini-game.");

        if (_miniGameOrder.Count == 0)
        {
            SetMiniGameOrder();
        }

        // Grab the next mini-game.
        Array<PackedScene> miniGame = _miniGameOrder[0];
        _miniGameOrder.RemoveAt(0);

        // Selection animation.
        if (_miniGames.Count > 1)
        {
            int targetInd = _miniGames.IndexOf(miniGame);
            Array<int> animationOrder = new Array<int>();
            for (int i = 0; i < _miniGames.Count; i++)
            {
                animationOrder.Add(i);
            }
            animationOrder.Remove(targetInd);
            for (int i = 0; i < NUM_SELECTION_HIGHLIGHTS; i++)
            {
                int highlightInd = i % animationOrder.Count;
                if (i == NUM_SELECTION_HIGHLIGHTS - 1)
                {
                    highlightInd = _miniGames.IndexOf(miniGame);
                }

                HighlightMiniGame(highlightInd);
                OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.MinigameScroll);
                float percentFinished = i / (float)NUM_SELECTION_HIGHLIGHTS;
                float waitTime = _selectionHoldTime.Sample(percentFinished);
                await ToSignal(GetTree().CreateTimer(waitTime), SceneTreeTimer.SignalName.Timeout);
            }
        }

        // Select the actual mini-game.
        OTMLogger.Instance.Info(this, $"{GetMiniGameNameFromScene(miniGame[0])} selected.");
        SelectedHighlightMiniGame(_miniGames.IndexOf(miniGame));
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.MinigameSelect);
        await ToSignal(GetTree().CreateTimer(1.0f), SceneTreeTimer.SignalName.Timeout);
        int miniGameVersion = GD.RandRange(0, miniGame.Count - 1);
        return miniGame[miniGameVersion];
    }

    private void SetMiniGameOrder()
    {
        OTMLogger.Instance.Info(this, "No mini-games in queue. Setting order.");

        _miniGameOrder = _miniGames.Duplicate();
        _miniGameOrder.Shuffle();
    }

    // Highlights a mini-game during our animation.
    private void HighlightMiniGame(int miniGameIndex)
    {
        if (_highlightedLabel != null)
        {
            _highlightedLabel.RemoveThemeColorOverride("font_color");
        }

        _miniGameLabels[miniGameIndex].AddThemeColorOverride("font_color", Colors.Goldenrod);
        _highlightedLabel = _miniGameLabels[miniGameIndex];
    }

    // Special highlight applied to the finally selected mini-game.
    private void SelectedHighlightMiniGame(int miniGameIndex)
    {
        if (_highlightedLabel != null)
        {
            _highlightedLabel.RemoveThemeColorOverride("font_color");
        }

        _miniGameLabels[miniGameIndex].AddThemeColorOverride("font_color", Colors.Gold);
        _highlightedLabel = _miniGameLabels[miniGameIndex];
    }

    private void EnsureSafeMiniGameSceneListSize(Array<Array<PackedScene>> sceneList)
    {
        if (sceneList.Count > 7)
        {
            sceneList.Resize(7);
        }
    }

    private Array<int> GetRandomIndices0Through6(int numIndices)
    {
        // Clamp number of indices returned between 0-7;
        numIndices = Mathf.Max(0, Mathf.Min(7, numIndices));
        
        Array<int> indices = new Array<int> { 0, 1, 2, 3, 4, 5, 6 };
        Array<int> selected = new Array<int>();
        for (int i = 0; i < numIndices; i++)
        {
            int randomInd = GD.RandRange(0, indices.Count - 1);
            selected.Add(indices[randomInd]);
            indices.RemoveAt(randomInd);
        }
        return selected;
    }

    private string GetMiniGameNameFromScene(PackedScene scene)
    {
        SceneState state = scene.GetState();
        for (int i = 0; i < state.GetNodePropertyCount(0); i++)
        {
            if (state.GetNodePropertyName(0, i) == "script")
            {
                Script script = state.GetNodePropertyValue(0, i).As<Script>();
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    foreach (Type type in assembly.GetTypes())
                    {
                        ScriptPathAttribute spa = type.GetCustomAttribute<ScriptPathAttribute>(false);
                        if (spa != null && spa.Path == script.ResourcePath)
                        {
                            if (type.IsAssignableTo(typeof(INameProvider)))
                            {
                                return type.GetMethod("OTMGetName", BindingFlags.Public | BindingFlags.Static).Invoke(null, null) as string;
                            }
                        }
                    }
                }
            }
        }
        return "";
    }

    public override void _Ready()
    {
        base._Ready();

        // Ensure we do not have more mini-games than spaces to put them on the shift schedule.
        EnsureSafeMiniGameSceneListSize(_ffaMiniGameScenes);
        EnsureSafeMiniGameSceneListSize(_2v2MiniGameScenes);
        EnsureSafeMiniGameSceneListSize(_3v1MiniGameScenes);
        EnsureSafeMiniGameSceneListSize(_teamMiniGameScenes);

        Array<Array<Array<PackedScene>>> sceneLists = new Array<Array<Array<PackedScene>>>
        {
            _ffaMiniGameScenes,
            _2v2MiniGameScenes,
            _3v1MiniGameScenes,
            _teamMiniGameScenes
        };

        // Ensure at least one mini-game exists.
        int numMiniGames = 0;
        foreach (Array<Array<PackedScene>> sceneList in sceneLists)
        {
            numMiniGames += sceneList.Count;
        }
        if (numMiniGames == 0)
        {
            OTMLogger.Instance.Fatal(this, "No mini-game references set.");
            return;
        }

        for (int listInd = 0; listInd < 4; listInd++)
        {
            int numScenes = sceneLists[listInd].Count;
            Array<int> randIndices = GetRandomIndices0Through6(numScenes);
            int containerChildOffset = listInd * 7;
            for (int i = 0; i < randIndices.Count; i++)
            {
                Array<PackedScene> miniGameScene = sceneLists[listInd][i];
                _miniGames.Add(miniGameScene);
                Label targetLabel = _miniGameContainer.GetChild<Label>(containerChildOffset + randIndices[i]);
                _miniGameLabels.Add(targetLabel);
                targetLabel.Text = GetMiniGameNameFromScene(miniGameScene[0]);
            }
        }
    }
}
