#nullable enable
using System;
using XC.Protocol.Serialization;

namespace XC.Protocol.Models
{
    /// <summary>
    /// Head and hand transforms of a player in their own play space (metres, Unity axes).
    /// Rotations are quaternions (x, y, z, w).
    /// </summary>
    public sealed class PlayerPose
    {
        /// <summary>Encoded size: 3 transforms × (3 + 4 floats) × 4 bytes.</summary>
        public const int SizeBytes = 3 * 7 * 4;

        /// <summary>Positions further away than this are rejected (play spaces are small).</summary>
        public const float MaxPositionMetres = 50f;

        /// <summary>Head: position xyz + rotation xyzw.</summary>
        public float[] Head { get; set; } = Identity();

        /// <summary>Left hand: position xyz + rotation xyzw.</summary>
        public float[] LeftHand { get; set; } = Identity();

        /// <summary>Right hand: position xyz + rotation xyzw.</summary>
        public float[] RightHand { get; set; } = Identity();

        /// <summary>Creates a transform at the origin without rotation.</summary>
        public static float[] Identity() => new float[] { 0f, 0f, 0f, 0f, 0f, 0f, 1f };

        /// <summary>True if all positions are within range and rotations are roughly unit quaternions.</summary>
        public bool IsValid() => IsValid(Head) && IsValid(LeftHand) && IsValid(RightHand);

        /// <summary>Writes this model.</summary>
        public void Write(XcWriter writer)
        {
            WriteTransform(writer, Head);
            WriteTransform(writer, LeftHand);
            WriteTransform(writer, RightHand);
        }

        /// <summary>Reads a model written by <see cref="Write"/>.</summary>
        public static PlayerPose Read(XcReader reader) => new PlayerPose
        {
            Head = ReadTransform(reader),
            LeftHand = ReadTransform(reader),
            RightHand = ReadTransform(reader),
        };

        private static bool IsValid(float[] t)
        {
            if (t.Length != 7)
            {
                return false;
            }

            for (int i = 0; i < 3; i++)
            {
                // Inverted check so NaN and Infinity are rejected too.
                if (!(Math.Abs(t[i]) <= MaxPositionMetres))
                {
                    return false;
                }
            }

            float lengthSquared = t[3] * t[3] + t[4] * t[4] + t[5] * t[5] + t[6] * t[6];
            return lengthSquared > 0.8f && lengthSquared < 1.2f;
        }

        private static void WriteTransform(XcWriter writer, float[] t)
        {
            for (int i = 0; i < 7; i++)
            {
                writer.WriteFloat(t[i]);
            }
        }

        private static float[] ReadTransform(XcReader reader)
        {
            var t = new float[7];
            for (int i = 0; i < 7; i++)
            {
                t[i] = reader.ReadFloat();
            }

            return t;
        }
    }
}
