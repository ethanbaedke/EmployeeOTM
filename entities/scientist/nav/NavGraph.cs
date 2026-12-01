using Godot;
using System.Collections.Generic;
using System.Linq;

// Left/Right is the range a scientist's center can stand on.
public class NavPlatform
{
    public int Id;
    public float Left;
    public float Right;
    public float Top;
    public readonly List<NavLink> Links = new List<NavLink>();

    public bool ContainsX(float x, float tolerance = 0.0f)
    {
        return x >= Left - tolerance && x <= Right + tolerance;
    }

    public float ClampX(float x)
    {
        return Mathf.Clamp(x, Left, Right);
    }
}

public enum NavLinkKind
{
    Jump,
    Drop,
}

public class NavLink
{
    public NavPlatform From;
    public NavPlatform To;
    public NavLinkKind Kind;
    public float TakeoffX;
    public float LandingX;
    // Set on jumps that need a running start: where the run toward TakeoffX begins.
    public float? RunUpX;

    // Where to steer mid-air: outside the target's edge until above it, then the landing point.
    // Shared by AIController and the graph's jump check so they fly the same path.
    public float AirAimX(float x, float feetY, float halfWidth)
    {
        if (Kind == NavLinkKind.Jump && feetY > To.Top)
        {
            if (x < To.Left - halfWidth)
            {
                return To.Left - halfWidth;
            }
            if (x > To.Right + halfWidth)
            {
                return To.Right + halfWidth;
            }
        }
        return LandingX;
    }
}

public class NavGraph
{
    // Measured in Build from a real scientist's collision shape.
    public readonly float ScientistHalfWidth;
    public readonly float ScientistHeight;
    // Distance from the scientist's origin down to its feet.
    public readonly float ScientistFeetOffset;

    private float MinPlatformWidth => ScientistHalfWidth * 2.0f;
    private const float MERGE_TOLERANCE = 2.0f;

    // Take off outside the target's edge to avoid hitting its underside.
    private const float TAKEOFF_OFFSET = 100.0f;
    private float LandingInset => ScientistHalfWidth * 2.0f;
    // Room to reach full speed from a stop, plus how far short of the run-up point the AI may stop.
    private static float RunUpDistance =>
        (float)(Scientist.MAX_GROUND_SPEED * Scientist.MAX_GROUND_SPEED / (2.0 * Scientist.MAX_GROUND_ACCELERATION)) + AIController.TAKEOFF_TOLERANCE;

    // Sideways reach from rolling off the edge's corner.
    private const float DROP_CORNER_REACH = 8.0f;

    // Link costs, in pixels of walking.
    private const float JUMP_COST = 250.0f;
    private const float DROP_COST = 50.0f;

    public readonly List<NavPlatform> Platforms = new List<NavPlatform>();
    public readonly List<Rect2> Solids = new List<Rect2>();

    // The scientist must be in the tree, since its global transform gives the scale and offset.
    private NavGraph(Scientist scientist)
    {
        CollisionShape2D colShape = scientist.GetChildren().OfType<CollisionShape2D>().First();
        // Throws if the shape type changes, rather than building a graph for the wrong size.
        CapsuleShape2D capsule = (CapsuleShape2D)colShape.Shape;
        Vector2 scale = colShape.GlobalTransform.Scale.Abs();

        ScientistHalfWidth = capsule.Radius * scale.X;
        ScientistHeight = capsule.Height * scale.Y;
        ScientistFeetOffset = colShape.GlobalPosition.Y - scientist.GlobalPosition.Y + ScientistHeight / 2.0f;
    }

    public static NavGraph Build(Node levelRoot, Rect2 bounds, Scientist scientist)
    {
        NavGraph graph = new NavGraph(scientist);
        graph.CollectSolids(levelRoot);
        graph.BuildPlatforms(bounds);
        graph.BuildLinks();

        int linkCount = graph.Platforms.Sum(p => p.Links.Count);
        OTMLogger.Instance.Info(graph, $"Built nav graph: {graph.Solids.Count} solids, {graph.Platforms.Count} platforms, {linkCount} links, scientist {graph.ScientistHalfWidth * 2.0f}x{graph.ScientistHeight} feet offset {graph.ScientistFeetOffset}.");
        return graph;
    }

    // Also finds the platform a scientist is standing on.
    public NavPlatform FindPlatformBelow(Vector2 point)
    {
        NavPlatform best = null;
        foreach (NavPlatform platform in Platforms)
        {
            if (platform.ContainsX(point.X, ScientistHalfWidth * 0.5f) == false)
            {
                continue;
            }
            if (platform.Top < point.Y - MERGE_TOLERANCE)
            {
                continue;
            }

            if (best == null || platform.Top < best.Top)
            {
                best = platform;
            }
        }
        return best;
    }

    public bool CanReach(Vector2 from, Vector2 to)
    {
        return FindPath(FindPlatformBelow(from), from.X, FindPlatformBelow(to), to.X) != null;
    }

    public IEnumerable<Vector2> StandingSpots()
    {
        float inset = ScientistHalfWidth * 2.0f;
        foreach (NavPlatform platform in Platforms)
        {
            foreach (float x in new[] { platform.Left + inset, (platform.Left + platform.Right) / 2.0f, platform.Right - inset })
            {
                yield return new Vector2(platform.ClampX(x), platform.Top - ScientistFeetOffset);
            }
        }
    }

    // Empty if already on the goal platform, null if unreachable.
    public List<NavLink> FindPath(NavPlatform start, float startX, NavPlatform goal, float goalX)
    {
        if (start == null || goal == null)
        {
            return null;
        }
        if (start == goal)
        {
            return new List<NavLink>();
        }

        // Dijkstra over links, not platforms, since the landing spot changes the walk to the next link.
        Dictionary<NavLink, float> cost = new Dictionary<NavLink, float>();
        Dictionary<NavLink, NavLink> cameFrom = new Dictionary<NavLink, NavLink>();
        HashSet<NavLink> visited = new HashSet<NavLink>();
        NavLink last = null;
        float totalCost = float.PositiveInfinity;

        foreach (NavLink link in start.Links)
        {
            cost[link] = Mathf.Abs(link.TakeoffX - startX) + LinkCost(link);
        }

        while (true)
        {
            NavLink current = null;
            foreach ((NavLink link, float c) in cost)
            {
                if (visited.Contains(link) == false && (current == null || c < cost[current]))
                {
                    current = link;
                }
            }
            // Nothing left can beat the best route.
            if (current == null || cost[current] >= totalCost)
            {
                break;
            }
            visited.Add(current);

            if (current.To == goal)
            {
                float goalCost = cost[current] + Mathf.Abs(goalX - current.LandingX);
                if (goalCost < totalCost)
                {
                    totalCost = goalCost;
                    last = current;
                }
            }

            // Leaving the goal and coming back can land closer to goalX.
            foreach (NavLink next in current.To.Links)
            {
                float newCost = cost[current] + Mathf.Abs(next.TakeoffX - current.LandingX) + LinkCost(next);
                if (cost.TryGetValue(next, out float oldCost) == false || newCost < oldCost)
                {
                    cost[next] = newCost;
                    cameFrom[next] = current;
                }
            }
        }

        if (last == null)
        {
            return null;
        }

        List<NavLink> path = new List<NavLink>();
        for (NavLink link = last; link != null; link = cameFrom.GetValueOrDefault(link))
        {
            path.Add(link);
        }
        path.Reverse();
        return path;
    }

    private static float LinkCost(NavLink link)
    {
        return Mathf.Abs(link.LandingX - link.TakeoffX) + (link.Kind == NavLinkKind.Jump ? JUMP_COST : DROP_COST);
    }

    private void CollectSolids(Node node)
    {
        if (node is StaticBody2D body)
        {
            foreach (Node child in body.GetChildren())
            {
                if (child is CollisionShape2D colShape && colShape.Disabled == false)
                {
                    AddSolid(body, colShape);
                }
            }
        }

        foreach (Node child in node.GetChildren())
        {
            CollectSolids(child);
        }
    }

    private void AddSolid(StaticBody2D body, CollisionShape2D colShape)
    {
        Transform2D xform = colShape.GlobalTransform;

        if (colShape.Shape is not RectangleShape2D rectShape)
        {
            OTMLogger.Instance.Warn(this, $"Skipping non-rectangle collision shape on {body.Name}.");
            return;
        }
        // Quarter turns stay axis-aligned (walls are rotated platforms); anything else can't be a Rect2.
        if (Mathf.IsZeroApprox(Mathf.Sin(2.0f * xform.Rotation)) == false || Mathf.IsZeroApprox(xform.Skew) == false)
        {
            OTMLogger.Instance.Warn(this, $"Skipping rotated collision shape on {body.Name}.");
            return;
        }

        Rect2 bounds = xform * new Rect2(-rectShape.Size / 2.0f, rectShape.Size);
        // Round off sub-pixel noise so equal heights compare equal.
        Vector2 start = bounds.Position.Round();
        Vector2 end = bounds.End.Round();
        Solids.Add(new Rect2(start, end - start));
    }

    private void BuildPlatforms(Rect2 bounds)
    {
        List<NavPlatform> surfaces = new List<NavPlatform>();

        for (int i = 0; i < Solids.Count; i++)
        {
            Rect2 solid = Solids[i];
            float top = solid.Position.Y;
            if (top < bounds.Position.Y || top > bounds.End.Y)
            {
                continue;
            }

            // Cut out anything blocking the space above the top edge.
            List<(float Left, float Right)> open = new List<(float, float)> { (solid.Position.X, solid.End.X) };
            for (int j = 0; j < Solids.Count; j++)
            {
                if (i == j)
                {
                    continue;
                }

                Rect2 other = Solids[j];
                bool intrudesAbove = other.Position.Y < top && other.End.Y > top - ScientistHeight;
                if (intrudesAbove)
                {
                    open = Subtract(open, other.Position.X - ScientistHalfWidth, other.End.X + ScientistHalfWidth);
                }
            }

            foreach ((float left, float right) in open)
            {
                surfaces.Add(new NavPlatform { Left = left, Right = right, Top = top });
            }
        }

        // Merge adjacent surfaces at the same height.
        surfaces.Sort((a, b) => a.Top != b.Top ? a.Top.CompareTo(b.Top) : a.Left.CompareTo(b.Left));
        List<NavPlatform> merged = new List<NavPlatform>();
        foreach (NavPlatform surface in surfaces)
        {
            NavPlatform last = merged.LastOrDefault();
            if (last != null
                && last.Top == surface.Top
                && surface.Left <= last.Right + MERGE_TOLERANCE)
            {
                last.Right = Mathf.Max(last.Right, surface.Right);
            }
            else
            {
                merged.Add(surface);
            }
        }

        foreach (NavPlatform platform in merged)
        {
            if (platform.Right - platform.Left < MinPlatformWidth)
            {
                continue;
            }

            platform.Id = Platforms.Count;
            Platforms.Add(platform);
        }
    }

    private void BuildLinks()
    {
        foreach (NavPlatform from in Platforms)
        {
            foreach (NavPlatform to in Platforms)
            {
                if (from == to)
                {
                    continue;
                }

                // Jumping down risks hitting the ceiling, so drop instead.
                if (to.Top > from.Top)
                {
                    TryAddDrop(from, to, -1.0f);
                    TryAddDrop(from, to, 1.0f);
                }
                else
                {
                    TryAddJump(from, to, -1.0f);
                    TryAddJump(from, to, 1.0f);
                }
            }
        }
    }

    // Side -1 is the target's left edge, 1 its right edge.
    private void TryAddJump(NavPlatform from, NavPlatform to, float side)
    {
        float edge = side < 0.0f ? to.Left : to.Right;

        // Prefer a standing jump, and the usual takeoff before a closer one that suits overhangs.
        foreach (bool running in new[] { false, true })
        {
            foreach (float offset in new[] { TAKEOFF_OFFSET, TAKEOFF_OFFSET / 2.0f })
            {
                float takeoffX = Mathf.Clamp(edge + side * offset, from.Left + ScientistHalfWidth, from.Right - ScientistHalfWidth);
                // Clamped under the target. The other side's jump covers this.
                if ((takeoffX - edge) * side < ScientistHalfWidth)
                {
                    continue;
                }

                // Narrow targets get the middle, not the far edge.
                float landingInset = Mathf.Min(LandingInset, (to.Right - to.Left) / 2.0f);
                NavLink link = new NavLink { From = from, To = to, Kind = NavLinkKind.Jump, TakeoffX = takeoffX, LandingX = to.ClampX(edge - side * landingInset) };
                if (running)
                {
                    link.RunUpX = takeoffX - Mathf.Sign(link.LandingX - takeoffX) * RunUpDistance;
                    // A running start needs room on our platform to run up.
                    if (from.ContainsX(link.RunUpX.Value) == false)
                    {
                        continue;
                    }
                }

                // Also rejects jumps too high or too far to reach.
                if (JumpLands(link))
                {
                    from.Links.Add(link);
                    return;
                }
            }
        }
    }

    // Side -1 walks off our left end, 1 off our right end.
    private void TryAddDrop(NavPlatform from, NavPlatform to, float side)
    {
        float edge = side < 0.0f ? from.Left : from.Right;

        // Land clear of our edge and fully on the target, or we'd roll off a corner.
        float landingX = Mathf.Clamp(edge + side * LandingInset, to.Left + ScientistHalfWidth, to.Right - ScientistHalfWidth);
        if ((landingX - edge) * side < ScientistHalfWidth)
        {
            return;
        }

        // The gap must be crossable at full speed during the fall.
        float nearEdge = side > 0.0f ? to.Left : to.Right;
        float gap = Mathf.Max(0.0f, (nearEdge - edge) * side);
        float fallTime = Mathf.Sqrt(2.0f * (to.Top - from.Top) / (float)Scientist.GRAVITY);
        if (gap > (float)Scientist.MAX_GROUND_SPEED * fallTime + DROP_CORNER_REACH)
        {
            return;
        }

        // Start past our edge so slight overhangs below don't count.
        float fallStart = edge + side * ScientistHalfWidth * 0.5f;
        Rect2 fallSpace = new Rect2(Mathf.Min(fallStart, landingX), from.Top - ScientistHeight, Mathf.Abs(landingX - fallStart), to.Top - from.Top + ScientistHeight);
        if (IsBlocked(fallSpace))
        {
            return;
        }

        from.Links.Add(new NavLink { From = from, To = to, Kind = NavLinkKind.Drop, TakeoffX = edge, LandingX = landingX });
    }

    // Tests the link the way AIController takes it: a standing jump from TakeoffX, or a full-speed
    // running jump that may leave up to a frame late, since the AI jumps on the first frame past it.
    private bool JumpLands(NavLink link)
    {
        if (link.RunUpX is not float runUpX)
        {
            return TraceJump(link, link.TakeoffX, 0.0f);
        }

        float runSpeed = Mathf.Sign(link.TakeoffX - runUpX) * (float)Scientist.MAX_GROUND_SPEED;
        float lateTakeoffX = link.TakeoffX + runSpeed / Engine.PhysicsTicksPerSecond;
        return TraceJump(link, link.TakeoffX, runSpeed) && TraceJump(link, lateTakeoffX, runSpeed);
    }

    // Steps one jump the way AIController flies it: takeoff at startX moving at startVx, jump held,
    // pushing past the target's edge until above it, then steering to the landing point.
    // shortcut: a box stands in for the capsule, so it's slightly conservative; simulate
    // Scientist itself if links go missing that bots can clearly make.
    private bool TraceJump(NavLink link, float startX, float startVx)
    {
        NavPlatform to = link.To;
        // Narrow tops (pillars) keep half their width as the landing window.
        float landingSlack = Mathf.Min(ScientistHalfWidth, (to.Right - to.Left) / 4.0f);
        float dt = 1.0f / Engine.PhysicsTicksPerSecond;
        float x = startX;
        float y = link.From.Top;
        float vx = startVx;
        float vy = -(float)Scientist.JUMP_FORCE;

        for (float t = 0.0f; t < 3.0f; t += dt)
        {
            float aimX = link.AirAimX(x, y, ScientistHalfWidth);
            float direction = AIController.SteerToward(aimX - x, vx, (float)Scientist.MAX_AIR_ACCELERATION, AIController.BRAKE_MARGIN);

            vx = Mathf.MoveToward(vx, direction * (float)Scientist.MAX_GROUND_SPEED, (float)Scientist.MAX_AIR_ACCELERATION * dt);
            vy = Mathf.MoveToward(vy, (float)Scientist.MAX_FALL_SPEED, (float)Scientist.GRAVITY * dt);
            float prevY = y;
            x += vx * dt;
            y += vy * dt;
            if (vy < 0.0f)
            {
                vy -= (float)Scientist.JUMP_HOLD_FORCE * dt;
            }

            // Must come down onto the top, not just be below it. Landing half a body inside the
            // edge (less on narrow tops) leaves slack for the AI leaving early or lagging a frame; tested bots miss by ~16px.
            if (vy > 0.0f && prevY <= to.Top && y >= to.Top && to.ContainsX(x, -landingSlack))
            {
                return true;
            }
            if (IsBlocked(new Rect2(x - ScientistHalfWidth, y - ScientistHeight, ScientistHalfWidth * 2.0f, ScientistHeight)))
            {
                // A ceiling bump only ends the rise, as MoveAndSlide does; anything else is a miss.
                if (vy < 0.0f && IsBlocked(new Rect2(x - ScientistHalfWidth, prevY - ScientistHeight, ScientistHalfWidth * 2.0f, ScientistHeight)) == false)
                {
                    y = prevY;
                    vy = 0.0f;
                    continue;
                }
                return false;
            }
        }
        return false;
    }

    private bool IsBlocked(Rect2 space)
    {
        foreach (Rect2 solid in Solids)
        {
            // Touching edges don't count, so our own platforms never block.
            if (solid.Intersects(space))
            {
                return true;
            }
        }
        return false;
    }

    private static List<(float Left, float Right)> Subtract(List<(float Left, float Right)> intervals, float cutLeft, float cutRight)
    {
        List<(float Left, float Right)> result = new List<(float, float)>();
        foreach ((float left, float right) in intervals)
        {
            if (cutRight <= left || cutLeft >= right)
            {
                result.Add((left, right));
                continue;
            }
            if (cutLeft > left)
            {
                result.Add((left, cutLeft));
            }
            if (cutRight < right)
            {
                result.Add((cutRight, right));
            }
        }
        return result;
    }
}
