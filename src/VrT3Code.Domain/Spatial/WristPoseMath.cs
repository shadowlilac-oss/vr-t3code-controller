using System.Numerics;

namespace VrT3Code.Domain.Spatial;

public enum WristHand
{
    Left = 0,
    Right = 1,
}

public readonly record struct RigidPose(Vector3 Position, Quaternion Rotation)
{
    public static RigidPose Identity => new(Vector3.Zero, Quaternion.Identity);

    public Matrix4x4 ToMatrix() =>
        Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Position);
}

public static class WristPoseMath
{
    public static RigidPose ComputeTopBarLocalPose(WristHand hand)
    {
        // Positioned above the inner forearm facing the user when looking at their watch hand.
        float sideSign = hand == WristHand.Left ? 1f : -1f;
        var offset = new Vector3(sideSign * 0.035f, 0.055f, 0.095f);
        var rotation = Quaternion.CreateFromYawPitchRoll(
            yaw: sideSign * 0.14f,
            pitch: -0.45f,
            roll: sideSign * 0.05f);

        return new RigidPose(offset, Quaternion.Normalize(rotation));
    }

    public static RigidPose ComputeDrawerLocalPose(
        RigidPose topBarLocalPose,
        float topBarHeightMeters,
        float drawerHeightMeters,
        float gapMeters = 0.008f,
        float hingeRadians = 0.16f)
    {
        float halfDrop = (topBarHeightMeters * 0.5f) + gapMeters + (drawerHeightMeters * 0.5f);
        Vector3 localDown = Vector3.Transform(new Vector3(0f, -halfDrop, 0f), topBarLocalPose.Rotation);
        Quaternion hinge = Quaternion.CreateFromAxisAngle(Vector3.UnitX, hingeRadians);
        Quaternion combinedRot = Quaternion.Normalize(topBarLocalPose.Rotation * hinge);

        // Nudge slightly forward along the tilted normal so the bottom edge hinges smoothly toward the viewer.
        Vector3 forwardNudge = Vector3.Transform(new Vector3(0f, 0f, 0.006f), combinedRot);
        return new RigidPose(topBarLocalPose.Position + localDown + forwardNudge, combinedRot);
    }

    public static RigidPose Combine(RigidPose parent, RigidPose localChild)
    {
        Vector3 worldPos = parent.Position + Vector3.Transform(localChild.Position, parent.Rotation);
        Quaternion worldRot = Quaternion.Normalize(parent.Rotation * localChild.Rotation);
        return new RigidPose(worldPos, worldRot);
    }

    public static float ComputeGlanceDot(RigidPose hmdPose, RigidPose panelWorldPose)
    {
        Vector3 panelNormal = Vector3.Normalize(Vector3.Transform(Vector3.UnitZ, panelWorldPose.Rotation));
        Vector3 toHead = hmdPose.Position - panelWorldPose.Position;
        if (toHead.LengthSquared() < 1e-6f)
        {
            return 1f;
        }

        Vector3 toHeadDir = Vector3.Normalize(toHead);
        float panelFacingUser = Vector3.Dot(panelNormal, toHeadDir);

        Vector3 headForward = Vector3.Normalize(Vector3.Transform(-Vector3.UnitZ, hmdPose.Rotation));
        Vector3 headToPanel = Vector3.Normalize(panelWorldPose.Position - hmdPose.Position);
        float userLookingAtPanel = Vector3.Dot(headForward, headToPanel);

        return Math.Min(panelFacingUser, userLookingAtPanel);
    }

    public static bool TryProjectPointOntoPanel(
        Vector3 worldPoint,
        RigidPose panelWorldPose,
        float panelWidthMeters,
        float panelHeightMeters,
        out Vector2 normalizedUv,
        out float signedDistanceMeters)
    {
        Quaternion invRot = Quaternion.Inverse(panelWorldPose.Rotation);
        Vector3 local = Vector3.Transform(worldPoint - panelWorldPose.Position, invRot);
        signedDistanceMeters = local.Z;

        float u = (local.X / panelWidthMeters) + 0.5f;
        float v = 0.5f - (local.Y / panelHeightMeters);
        normalizedUv = new Vector2(u, v);

        return u >= 0f && u <= 1f && v >= 0f && v <= 1f;
    }
}
