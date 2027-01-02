using System;
using UnityEngine;

namespace Zhulu.Presentation
{
    // The editor imports one shared mesh and local-space tracks per unit type.
    // A battle only instantiates the bone transforms, never a copy of the geometry.
    public sealed class HanModelAsset : ScriptableObject
    {
        [Serializable]
        public struct Joint
        {
            public string Name;
            public int Parent;
            public Vector3 Offset;
        }

        public enum Channel { Position, Rotation, Scale }

        [Serializable]
        public struct Track
        {
            public int Bone;
            public Channel Kind;
            public Vector4[] Keys;
        }

        [Serializable]
        public sealed class Clip
        {
            public string Name;
            public float Duration;
            public Track[] Tracks;
        }

        [Serializable]
        public struct Sole
        {
            public int Bone;
            public Vector3[] Points;
        }
        public Sole[] Soles;
        public Mesh Geometry;
        public bool BlendedSkin;
        // Mobile crowd detail shares the same bind poses and action tracks.
        public Mesh Crowd;
        // Static additions share the animated building's bind-space origin.
        // A level-three addition includes all retained level-two details.
        public Mesh Upgrade2, Upgrade3;
        // Resting rubble supplements the rigid pieces carried in UV1/UV2.
        public Mesh Ruins;
        public Joint[] Joints;
        public Clip[] Clips;

        public Clip Find(string name)
        {
            foreach (var clip in Clips)
                if (clip.Name == name) return clip;
            return null;
        }
    }
}
