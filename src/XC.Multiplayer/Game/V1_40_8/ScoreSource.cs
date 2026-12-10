#nullable enable
using System;
using UnityEngine;
using XC.Multiplayer.Game.Abstractions;
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// Reads score, accuracy, combo and energy of the running level.
    /// </summary>
    /// <remarks>
    /// The game objects live in the GameCore scene, which is not reachable from our
    /// player-context installer, so they are looked up once in the scene.
    /// Verified: 1.40.8 (docs/game-hooks.md H6).
    /// </remarks>
    internal sealed class ScoreSource : IScoreSource, IDisposable
    {
        private const int PercentPerUnit = 100;
        private const int BasisPointsPerUnit = 10000;

        private ScoreController? _score;
        private RelativeScoreAndImmediateRankCounter? _relative;
        private ComboController? _combo;
        private GameEnergyCounter? _energy;
        private int _currentCombo;
        private int _comboBreaks;

        public ScoreSnapshot Snapshot()
        {
            Resolve();
            return new ScoreSnapshot
            {
                Score = Math.Max(0, _score != null ? _score.modifiedScore : 0),
                AccuracyBasisPoints = (ushort)Mathf.Clamp(Mathf.RoundToInt((_relative != null ? _relative.relativeScore : 0f) * BasisPointsPerUnit), 0, BasisPointsPerUnit),
                Combo = _currentCombo,
                Misses = _comboBreaks,
                EnergyPercent = (byte)Mathf.Clamp(Mathf.RoundToInt((_energy != null ? _energy.energy : 1f) * PercentPerUnit), 0, PercentPerUnit),
            };
        }

        public void Dispose()
        {
            if (_combo != null)
            {
                _combo.comboDidChangeEvent -= OnComboChanged;
                _combo.comboBreakingEventHappenedEvent -= OnComboBroken;
            }
        }

        private void Resolve()
        {
            if (_score == null)
            {
                _score = UnityEngine.Object.FindObjectOfType<ScoreController>();
            }

            if (_relative == null)
            {
                _relative = UnityEngine.Object.FindObjectOfType<RelativeScoreAndImmediateRankCounter>();
            }

            if (_energy == null)
            {
                _energy = UnityEngine.Object.FindObjectOfType<GameEnergyCounter>();
            }

            if (_combo == null)
            {
                _combo = UnityEngine.Object.FindObjectOfType<ComboController>();
                if (_combo != null)
                {
                    // There is no public "current combo" property, so it is tracked from the event.
                    _combo.comboDidChangeEvent += OnComboChanged;
                    _combo.comboBreakingEventHappenedEvent += OnComboBroken;
                }
            }
        }

        private void OnComboChanged(int combo) => _currentCombo = combo;

        private void OnComboBroken() => _comboBreaks++;
    }
}
