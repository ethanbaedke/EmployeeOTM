using Godot;

// Timers that belong to a node, as a replacement for GetTree().CreateTimer in scenes that can be paused or torn down.
// A tree timer keeps counting while the game is paused, and still fires after the node that started it is freed,
// which resumes code on a node that no longer exists. These timers stop while their node is paused,
// and are freed with it, so whatever waits on them never resumes.
public static class NodeTimers
{
    // Fires once after the given time, then frees itself.
    public static Timer CreateOwnedTimer(this Node node, double seconds, bool ignoreTimeScale = false)
    {
        Timer timer = new Timer
        {
            OneShot = true,
            IgnoreTimeScale = ignoreTimeScale,
        };
        node.AddChild(timer, false, Node.InternalMode.Back);
        timer.Timeout += timer.QueueFree;
        // Timers can't be started at zero. The shortest wait still fires on the next frame, like a tree timer would.
        timer.Start(Mathf.Max(seconds, 0.001));
        return timer;
    }

    // Use with await, like ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout).
    public static SignalAwaiter WaitSeconds(this Node node, double seconds, bool ignoreTimeScale = false)
    {
        return node.ToSignal(node.CreateOwnedTimer(seconds, ignoreTimeScale), Timer.SignalName.Timeout);
    }
}
