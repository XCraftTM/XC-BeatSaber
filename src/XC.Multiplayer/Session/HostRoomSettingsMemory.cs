#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using XC.Protocol;
using XC.Protocol.Models;

namespace XC.Multiplayer.Session
{
    /// <summary>
    /// Pure helper for persisting and re-applying the host's left-panel room settings
    /// (excluding <see cref="RoomSettings.IsPublic"/> and <see cref="RoomSettings.MaxPlayers"/>
    /// so private rooms are never exposed by surprise or resized below active capacity).
    /// </summary>
    internal static class HostRoomSettingsMemory
    {
        /// <summary>Returns true when any persisted host setting differs between <paramref name="a"/> and <paramref name="b"/>.</summary>
        public static bool HasRememberedFieldsChanged(RoomSettings a, RoomSettings b) =>
            a.ResultsTimeoutSec != b.ResultsTimeoutSec
            || a.AllowScoreSubmission != b.AllowScoreSubmission
            || a.Layout != b.Layout
            || a.CountdownSec != b.CountdownSec
            || a.SkipResults != b.SkipResults
            || a.SongSelection != b.SongSelection
            || a.PerPlayerDifficulty != b.PerPlayerDifficulty
            || a.PerPlayerModifiers != b.PerPlayerModifiers;

        /// <summary>Copies and clamps <paramref name="settings"/> for disk storage (always keeping IsPublic false).</summary>
        public static RoomSettings SanitizeForStorage(RoomSettings settings)
        {
            RoomSettings clamped = settings.Clamped(ProtocolInfo.MaxPlayersPerRoom);
            clamped.IsPublic = false;
            clamped.MaxPlayers = ProtocolInfo.MaxPlayersPerRoom;
            return clamped;
        }

        /// <summary>
        /// Normalizes a blocked-mod list to match server validation (trimmed, non-empty, length-bounded,
        /// case-insensitive unique, capped at <see cref="ProtocolInfo.MaxForbiddenMods"/>).
        /// </summary>
        public static List<string> NormalizeForbiddenMods(IEnumerable<string>? forbiddenModIds)
        {
            var result = new List<string>();
            if (forbiddenModIds == null)
            {
                return result;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in forbiddenModIds)
            {
                string trimmed = (raw ?? string.Empty).Trim();
                if (trimmed.Length == 0 || trimmed.Length > ProtocolInfo.MaxModIdLength)
                {
                    continue;
                }

                if (seen.Add(trimmed))
                {
                    result.Add(trimmed);
                    if (result.Count >= ProtocolInfo.MaxForbiddenMods)
                    {
                        break;
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Merges <paramref name="savedDefaults"/> onto <paramref name="currentRoomSettings"/> while keeping the
        /// room's current <see cref="RoomSettings.IsPublic"/> and <see cref="RoomSettings.MaxPlayers"/>.
        /// Returns null when the room already matches the saved defaults.
        /// </summary>
        public static RoomSettings? MergeForRoom(RoomSettings currentRoomSettings, RoomSettings? savedDefaults)
        {
            if (savedDefaults == null)
            {
                return null;
            }

            RoomSettings clampedSaved = SanitizeForStorage(savedDefaults);
            if (!HasRememberedFieldsChanged(currentRoomSettings, clampedSaved))
            {
                return null;
            }

            RoomSettings merged = currentRoomSettings.Copy();
            merged.ResultsTimeoutSec = clampedSaved.ResultsTimeoutSec;
            merged.AllowScoreSubmission = clampedSaved.AllowScoreSubmission;
            merged.Layout = clampedSaved.Layout;
            merged.CountdownSec = clampedSaved.CountdownSec;
            merged.SkipResults = clampedSaved.SkipResults;
            merged.SongSelection = clampedSaved.SongSelection;
            merged.PerPlayerDifficulty = clampedSaved.PerPlayerDifficulty;
            merged.PerPlayerModifiers = clampedSaved.PerPlayerModifiers;
            return merged;
        }

        /// <summary>
        /// Returns the normalized blocked-mod list to send when <paramref name="savedMods"/> is non-null
        /// and differs from <paramref name="currentRoomMods"/>; returns null when no update is needed.
        /// </summary>
        public static List<string>? BuildRulesToApply(IReadOnlyList<string> currentRoomMods, IEnumerable<string>? savedMods)
        {
            if (savedMods == null)
            {
                return null;
            }

            List<string> normalizedSaved = NormalizeForbiddenMods(savedMods);
            List<string> normalizedCurrent = NormalizeForbiddenMods(currentRoomMods);
            if (normalizedSaved.Count == normalizedCurrent.Count
                && normalizedSaved.SequenceEqual(normalizedCurrent, StringComparer.OrdinalIgnoreCase))
            {
                return null;
            }

            return normalizedSaved;
        }
    }
}
