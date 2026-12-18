using System.Numerics;
using Valve.VR;
using VrT3Code.Domain.Spatial;

namespace VrT3Code.VrRuntime.OpenVr;

/// <summary>
/// Converts between OpenVR's row-major HmdMatrix34_t and System.Numerics RigidPose.
/// </summary>
public static class OpenVrMatrixAdapter
{
    public static RigidPose ToRigidPose(in HmdMatrix34_t m)
    {
        // System.Numerics Matrix4x4 is row-vector (translation in M41..M43),
        // while OpenVR HmdMatrix34_t is column-vector (translation in m3, m7, m11).
        var rotMat = new Matrix4x4(
            m.m0, m.m4, m.m8, 0f,
            m.m1, m.m5, m.m9, 0f,
            m.m2, m.m6, m.m10, 0f,
            0f, 0f, 0f, 1f);

        Quaternion rotation = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(rotMat));
        var position = new Vector3(m.m3, m.m7, m.m11);
        return new RigidPose(position, rotation);
    }

    public static HmdMatrix34_t ToOpenVrMatrix(RigidPose pose)
    {
        Matrix4x4 r = Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(pose.Rotation));
        return new HmdMatrix34_t
        {
            m0 = r.M11,
            m1 = r.M21,
            m2 = r.M31,
            m3 = pose.Position.X,

            m4 = r.M12,
            m5 = r.M22,
            m6 = r.M32,
            m7 = pose.Position.Y,

            m8 = r.M13,
            m9 = r.M23,
            m10 = r.M33,
            m11 = pose.Position.Z,
        };
    }
}
