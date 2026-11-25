#nullable enable
using System;
using XC.Multiplayer.Game.Abstractions;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// Note cuts/misses of the local player from the game's BeatmapObjectManager
    /// (noteWasCutEvent, noteWasMissedEvent). Verified: 1.40.8 (docs/game-hooks.md H6b).
    /// </summary>
    internal sealed class NoteEventSource : INoteEventSource, IInitializable, IDisposable
    {
        private const byte BombColor = 255;
        private readonly BeatmapObjectManager _objects;

        public NoteEventSource(BeatmapObjectManager objects) => _objects = objects;

        public event Action<NoteEvent>? NoteHappened;

        public void Initialize()
        {
            _objects.noteWasCutEvent += OnCut;
            _objects.noteWasMissedEvent += OnMissed;
        }

        public void Dispose()
        {
            _objects.noteWasCutEvent -= OnCut;
            _objects.noteWasMissedEvent -= OnMissed;
        }

        /// <summary>Same identification as <see cref="NoteReplay"/> uses to find the note again.</summary>
        internal static NoteEvent Describe(NoteData note, NoteResult result) => new NoteEvent
        {
            NoteTimeSec = note.time,
            LineIndex = (byte)Math.Max(0, Math.Min(255, note.lineIndex)),
            LineLayer = (byte)Math.Max(0, Math.Min(255, (int)note.noteLineLayer)),
            Color = note.gameplayType == NoteData.GameplayType.Bomb ? BombColor : (byte)Math.Max(0, (int)note.colorType),
            Result = result,
        };

        private void OnCut(NoteController controller, in NoteCutInfo info)
        {
            NoteData note = controller.noteData;
            NoteResult result = note.gameplayType == NoteData.GameplayType.Bomb ? NoteResult.BombHit
                : info.allIsOK ? NoteResult.GoodCut : NoteResult.BadCut;
            NoteHappened?.Invoke(Describe(note, result));
        }

        private void OnMissed(NoteController controller)
        {
            // Bombs that fly past are not mistakes.
            if (controller.noteData.gameplayType != NoteData.GameplayType.Bomb)
            {
                NoteHappened?.Invoke(Describe(controller.noteData, NoteResult.Miss));
            }
        }
    }
}
