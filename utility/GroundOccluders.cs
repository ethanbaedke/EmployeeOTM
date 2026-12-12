using Godot;

/// <summary>
/// Gives solid ground a LightOccluder2D so GPU particles (such as the Scientist's dust) collide with it.
///
/// 2D GPU particles don't collide with physics shapes. They collide with the signed distance field built
/// from LightOccluder2D nodes. Rather than hand-placing an occluder on every platform, this walks a scene
/// and adds one matching each rectangle collision shape on a StaticBody2D. The occluder is a child of the
/// collision shape, so it follows the body if it moves and is freed along with it.
///
/// There are no 2D lights in the game, so the occluders only affect particle collision.
/// </summary>
public static class GroundOccluders
{
    private const string OCCLUDER_NAME = "GroundOccluder";

    public static void AddToScene(Node root, object logSource)
    {
        int added = 0;
        AddRecursive(root, logSource, ref added);
        OTMLogger.Instance.Info(logSource, $"Added {added} ground occluders for particle collision.");
    }

    private static void AddRecursive(Node node, object logSource, ref int added)
    {
        if (node is CollisionShape2D collisionShape && collisionShape.GetParent() is StaticBody2D)
        {
            TryAddOccluder(collisionShape, logSource, ref added);
        }

        foreach (Node child in node.GetChildren())
        {
            AddRecursive(child, logSource, ref added);
        }
    }

    private static void TryAddOccluder(CollisionShape2D collisionShape, object logSource, ref int added)
    {
        if (collisionShape.HasNode(OCCLUDER_NAME))
        {
            return;
        }

        if (collisionShape.Shape is not RectangleShape2D rectangle)
        {
            OTMLogger.Instance.Warn(logSource, $"{collisionShape.GetPath()} isn't a rectangle, so particles won't collide with it.");
            return;
        }

        Vector2 half = rectangle.Size / 2.0f;
        OccluderPolygon2D polygon = new OccluderPolygon2D
        {
            Polygon = [new Vector2(-half.X, -half.Y), new Vector2(half.X, -half.Y), new Vector2(half.X, half.Y), new Vector2(-half.X, half.Y)],
        };

        LightOccluder2D occluder = new LightOccluder2D
        {
            Name = OCCLUDER_NAME,
            Occluder = polygon,
        };
        collisionShape.AddChild(occluder);
        added++;
    }
}
