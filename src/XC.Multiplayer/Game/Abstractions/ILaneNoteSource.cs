#nullable enable
using System.Collections.Generic;
using UnityEngine;
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>How a lane note looks.</summary>
    internal enum LaneNoteKind
    {
        Arrow,
        Dot,
        Bomb,
    }

    /// <summary>A note of the level for the others' lanes.</summary>
    internal readonly struct LaneNote
    {
        public LaneNote(NoteEvent note, float rotationDeg, LaneNoteKind kind)
        {
            Note = note;
            RotationDeg = rotationDeg;
            Kind = kind;
        }

        /// <summary>Time, line, layer and colour; the same identification as the note events.</summary>
        public NoteEvent Note { get; }

        /// <summary>Rotation of the arrow around the flight direction (degrees, like the game).</summary>
        public float RotationDeg { get; }

        public LaneNoteKind Kind { get; }
    }

    /// <summary>A wall of the level for the others' lanes (lines 0..3 from the left, layers 0..2 from the bottom).</summary>
    internal readonly struct LaneWall
    {
        public LaneWall(float timeSec, float durationSec, int lineIndex, int width, int lineLayer, int height)
        {
            TimeSec = timeSec;
            DurationSec = durationSec;
            LineIndex = lineIndex;
            Width = width;
            LineLayer = lineLayer;
            Height = height;
        }

        public float TimeSec { get; }

        public float DurationSec { get; }

        public int LineIndex { get; }

        public int Width { get; }

        public int LineLayer { get; }

        public int Height { get; }
    }

    /// <summary>One note shown on a lane (the game's note model).</summary>
    internal interface ILaneNoteVisual
    {
        Transform Transform { get; }

        /// <summary>Note colour (keeps the model's glow settings).</summary>
        void SetColor(Color color);
    }

    /// <summary>One wall shown on a lane (the game's own StretchableObstacle model).</summary>
    internal interface ILaneWallVisual
    {
        Transform Transform { get; }

        /// <summary>Updates wall dimensions, colour and UV scroll offset (origin at centerX, bottomY, nearZ).</summary>
        void SetLayout(float width, float height, float length, Color color, float manualUvOffset);
    }

    /// <summary>The level as it runs locally, for the other players' lanes.</summary>
    internal interface ILaneNoteSource
    {
        /// <summary>All notes and bombs of the level, ordered by time.</summary>
        IReadOnlyList<LaneNote> Notes { get; }

        /// <summary>All walls of the level, ordered by time.</summary>
        IReadOnlyList<LaneWall> Walls { get; }

        /// <summary>Current song time of the local level, seconds.</summary>
        float SongTime { get; }

        /// <summary>Colour of a note colour (0 left, 1 right) in the local colour scheme.</summary>
        Color ColorFor(byte color);

        /// <summary>Wall colour of the local colour scheme.</summary>
        Color WallColor { get; }

        /// <summary>True once Beat Saber's own StretchableObstacle template has been captured.</summary>
        bool HasWallTemplate { get; }

        /// <summary>
        /// A copy of the game's note model of this kind under <paramref name="parent"/>; null until the
        /// level has shown such a note itself (the models are copied from the first local one).
        /// </summary>
        ILaneNoteVisual? CreateVisual(LaneNoteKind kind, Transform parent);

        /// <summary>
        /// A copy of the game's own StretchableObstacle wall visual under <paramref name="parent"/>;
        /// null if no local ObstacleController could be captured yet.
        /// </summary>
        ILaneWallVisual? CreateWallVisual(Transform parent);
    }
}
