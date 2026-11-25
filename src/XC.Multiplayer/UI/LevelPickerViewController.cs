#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using BeatSaberMarkupLanguage.ViewControllers;
using HMUI;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.UI
{
    /// <summary>Host picks a level from the locally installed ones.</summary>
    [ViewDefinition("XC.Multiplayer.UI.LevelPickerView.bsml")]
    internal sealed class LevelPickerViewController : BSMLAutomaticViewController
    {
        private MultiplayerSession _session = null!;
        private ILevelCatalog _catalog = null!;
        private IReadOnlyList<LevelInfo> _levels = Array.Empty<LevelInfo>();

        [UIComponent("level-list")]
        private CustomListTableData _list = null!;

        public event Action? Finished;

        private SiraUtil.Logging.SiraLog _log = null!;

        [Inject]
        public void Construct(MultiplayerSession session, ILevelCatalog catalog, SiraUtil.Logging.SiraLog log)
        {
            _log = log;
            _session = session;
            _catalog = catalog;
        }

        [UIValue("difficulty-options")]
        public List<object> DifficultyOptions => Enum.GetNames(typeof(Difficulty)).Cast<object>().ToList();

        /// <summary>Room modifier: nobody fails (the other modifiers follow later).</summary>
        [UIValue("no-fail")]
        public bool NoFail { get; set; }

        [UIValue("difficulty")]
        public string Difficulty { get; set; } = nameof(XC.Protocol.Models.Difficulty.Normal);

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            _ = LoadLevelsAsync();
        }

        private async System.Threading.Tasks.Task LoadLevelsAsync()
        {
            _levels = await _catalog.GetLevelsAsync();
            _list.Data = _levels.Select(l => new CustomListTableData.CustomCellInfo(l.SongName, $"{l.SongAuthor} · {l.Mapper}")).ToList();
            _list.TableView.ReloadData();
            _log.Debug($"Level picker shows {_levels.Count} level(s).");
        }

        [UIAction("level-selected")]
        private void LevelSelected(TableView table, int index)
        {
            LevelInfo level = _levels[index];
            var wanted = (Difficulty)Enum.Parse(typeof(Difficulty), Difficulty);

            // Use the wanted difficulty if the map has it, otherwise the closest one.
            Difficulty difficulty = level.StandardDifficulties.OrderBy(d => Math.Abs((int)d - (int)wanted)).First();
            _session.SelectLevel(new LevelSelection
            {
                Level = new LevelRef { LevelId = level.LevelId, Characteristic = "Standard", Difficulty = difficulty },
                SongName = Truncate(level.SongName),
                SongAuthor = Truncate(level.SongAuthor),
                Mapper = Truncate(level.Mapper),
                Modifiers = NoFail ? ModifierFlags.NoFail : ModifierFlags.None,
            });
            Finished?.Invoke();
        }

        private static string Truncate(string text) =>
            text.Length <= LevelSelection.MaxDisplayTextLength ? text : text.Substring(0, LevelSelection.MaxDisplayTextLength);
    }
}
