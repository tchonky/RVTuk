// RVTuk.UI/ViewModels/FamilyBrowserItemViewModel.cs
using System;
using System.Collections.Generic;
using System.Windows.Media.Imaging;
using System.Linq;
using RVTuk.Core.FamilyBrowser.Models;
using RVTuk.Core.FamilyBrowser.Standards;
using RVTuk.Core.FamilyBrowser.Util;

using RVTuk.UI.Shared.ViewModels;

namespace RVTuk.UI.FamilyBrowser.ViewModels
{
    public class FamilyBrowserItemViewModel : ViewModelBase
    {
        private VersionStatus _versionStatus;

        public FamilyBrowserItem Model { get; }

        public long Id => Model.Id;
        public string FileName => Model.FileName;
        // Never System.IO.Path here: model-only rows carry in-project family names, which
        // may contain characters that are illegal in paths (") — net48 Path APIs throw on them.
        public string DisplayName => FamilyFileName.WithoutRfaExtension(Model.FileName);
        public string? Category => Model.Category;
        public string RelativePath => Model.RelativePath;
        public string? Tags => Model.Tags;

        /// <summary>Takes freshly read tags (Edit Info, or the detail pane's re-read).</summary>
        public void SetTags(string? tags)
        {
            Model.Tags = tags;
            _allTags = null;
            OnPropertyChanged(nameof(Tags));
        }

        // An open fix request names this family (set from the DB\Requests folder).
        private bool _isFixRequested;
        public bool IsFixRequested
        {
            get => _isFixRequested;
            set
            {
                if (_isFixRequested == value) return;
                _isFixRequested = value;
                _allTags = null;
                OnPropertyChanged();
            }
        }

        // How the family meets the office parameter standard, from the index: one result per
        // rule covering its category. Empty when there is no standard or the family is not
        // deep-scanned (nothing is known, so nothing is flagged).
        private IReadOnlyList<RuleResult> _standardResults = Array.Empty<RuleResult>();
        public IReadOnlyList<RuleResult> StandardResults
        {
            get => _standardResults;
            set
            {
                _standardResults = value;
                _allTags = null;
                OnPropertyChanged();
                OnPropertyChanged(nameof(StandardProblemCount));
                OnPropertyChanged(nameof(HasStandardProblems));
                OnPropertyChanged(nameof(StandardToolTip));
            }
        }
        public int StandardProblemCount => _standardResults.Count(r => r.IsProblem);
        public bool HasStandardProblems => StandardProblemCount > 0;
        public string StandardToolTip => "Off the office parameter standard:\n" +
            string.Join("\n", _standardResults.Where(r => r.IsProblem).Select(r => $"{r.Rule.Name}: {(r.State == RuleState.Ok && r.NeedsFormula ? "no formula" : Label(r.State))}"));

        public static string Label(RuleState s) => s switch
        {
            RuleState.Missing => "missing",
            RuleState.WrongGroup => "wrong group",
            RuleState.TypeDiffers => "type / instance differs",
            RuleState.NameClash => "name clash",
            _ => "OK",
        };

        // Own tags plus the built-in ones (Project, Library, Fix requested, Not standard), kept
        // until one of their inputs changes: the search reads them for every family on every keystroke.
        private IReadOnlyList<string>? _allTags;
        public IReadOnlyList<string> AllTags =>
            _allTags ??= FamilyFilter.TagsOf(Model.Tags, _versionStatus, _isFixRequested, HasStandardProblems);

        // Value of the _Version shared parameter — from the library index for indexed rows,
        // from the loaded family (symbols, else a placed instance) for model-only rows.
        // Shown next to the row flags.
        public string? Version => Model.Version;
        public bool HasVersion => !string.IsNullOrWhiteSpace(Model.Version);

        // True when _Version is an instance parameter — in the library .rfa (deep scan) or in
        // the loaded copy (sync's instance fallback). Off-standard: the version renders red so
        // the user knows the family needs its parameter changed to a type parameter.
        public bool VersionIsInstance
        {
            get => Model.VersionIsInstance;
            set
            {
                if (Model.VersionIsInstance == value) return;
                Model.VersionIsInstance = value;
                OnPropertyChanged();
            }
        }

        public bool IsFavorite
        {
            get => Model.IsFavorite;
            set
            {
                if (Model.IsFavorite == value) return;
                Model.IsFavorite = value;
                OnPropertyChanged();
            }
        }

        public VersionStatus VersionStatus
        {
            get => _versionStatus;
            set
            {
                SetProperty(ref _versionStatus, value);
                _allTags = null;
                OnPropertyChanged(nameof(ShowUpToDate));
                OnPropertyChanged(nameof(ShowUpdateAvailable));
                OnPropertyChanged(nameof(ShowUnknown));
                OnPropertyChanged(nameof(IsModelOnly));
                OnPropertyChanged(nameof(ShowDuplicate));
            }
        }

        public bool ShowUpToDate => _versionStatus == VersionStatus.UpToDate;
        public bool ShowUpdateAvailable => _versionStatus == VersionStatus.UpdateAvailable;

        // Loaded in the project, but nothing says whether it matches the library (FamilySourceCheck).
        public bool ShowUnknown => _versionStatus == VersionStatus.Unknown;
        public const string UnknownToolTip =
            "Loaded in the project, but RVTuk can't tell whether it matches the library: it was loaded " +
            "before RVTuk noted where families come from, or from outside the library, and there is no " +
            "Version to compare. Load it once from here to check it from then on.";

        // The library file as of the last ⟳ (size, last write UTC), for re-judging after a Rescan.
        private long? _libraryFileSize;
        private DateTime? _libraryFileModifiedUtc;

        // A synthetic row for a family loaded in the project but absent from the library.
        // It has no .rfa, no DB row (Id 0), no thumbnail — every library-backed action
        // (load, favourite, edit info, rescan, open in editor) must be disabled for it.
        public bool IsModelOnly => _versionStatus == VersionStatus.ModelOnly;

        // In the project, but the library has several copies of this file name: no verdict,
        // and Update All leaves it alone until the maintainer removes the extra copies.
        public bool ShowDuplicate => _versionStatus == VersionStatus.DuplicateInLibrary;
        private IReadOnlyList<string>? _duplicatePaths;
        public string? DuplicateToolTip => _duplicatePaths == null ? null
            : $"{_duplicatePaths.Count} copies in the library:\n" + string.Join("\n", _duplicatePaths);

        // Decoded on first bind, not when the list loads: the row list is virtualised, so most
        // rows are never drawn. A bad PNG decodes to null once rather than on every bind.
        private BitmapSource? _thumbnail;
        private bool _thumbnailDecoded;
        public BitmapSource? Thumbnail
        {
            get
            {
                if (!_thumbnailDecoded)
                {
                    _thumbnailDecoded = true;
                    _thumbnail = Model.ThumbnailPng != null ? LoadBitmap(Model.ThumbnailPng) : null;
                }
                return _thumbnail;
            }
        }

        // The copy loaded in the project, as of the last Sync — kept so a Rescan can re-judge.
        private ProjectFamilyInfo? _inProject;
        public string? ProjectVersion => _inProject?.Version;

        /// <summary>The family's exact name in the project (it can differ in case from the file).</summary>
        public string ProjectFamilyName => _inProject?.Name ?? DisplayName;

        public FamilyBrowserItemViewModel(FamilyBrowserItem model)
        {
            Model = model;
            _versionStatus = model.VersionStatus;
        }

        /// <summary>Judges this library row against the copy loaded in the project (Sync):
        /// _Version, then the library file against the size and date noted when it was loaded.</summary>
        public void CompareWithProject(ProjectFamilyInfo loaded, long? libraryFileSize, DateTime? libraryFileModifiedUtc)
        {
            _inProject = loaded;
            _libraryFileSize = libraryFileSize;
            _libraryFileModifiedUtc = libraryFileModifiedUtc;
            VersionStatus = FamilySourceCheck.Judge(Model.Version, loaded, libraryFileSize, libraryFileModifiedUtc);
            // Red flag if *either* copy still carries _Version at instance level — the library
            // flag comes from the index (deep scan), the loaded copy's from Sync's fallback.
            if (loaded.VersionIsInstance) VersionIsInstance = true;
        }

        /// <summary>Marks a library row whose name has several library copies (Sync).</summary>
        public void MarkDuplicate(ProjectFamilyInfo projectFamily, IReadOnlyList<string> relativePaths)
        {
            _inProject = projectFamily;
            _duplicatePaths = relativePaths;
            VersionStatus = VersionStatus.DuplicateInLibrary;
            OnPropertyChanged(nameof(DuplicateToolTip));
        }

        /// <summary>Takes the re-read DB row after a single-family Rescan.</summary>
        public void Refresh(FamilyBrowserItem fresh)
        {
            Model.Category = fresh.Category;
            Model.Version = fresh.Version;
            VersionIsInstance = fresh.VersionIsInstance;
            OnPropertyChanged(nameof(Category));
            OnPropertyChanged(nameof(Version));
            OnPropertyChanged(nameof(HasVersion));
            UpdateThumbnail(fresh.ThumbnailPng);
            if (_inProject != null && _duplicatePaths == null)
                CompareWithProject(_inProject, _libraryFileSize, _libraryFileModifiedUtc);
        }

        /// <summary>
        /// Replaces the preview image (e.g. after a single-family rescan re-extracts it).
        /// Raises PropertyChanged so both the list row and the detail pane update live.
        /// </summary>
        public void UpdateThumbnail(byte[]? pngData)
        {
            Model.ThumbnailPng = pngData;
            _thumbnailDecoded = false;
            OnPropertyChanged(nameof(Thumbnail));
        }

        private static BitmapSource? LoadBitmap(byte[] pngData)
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.StreamSource = new System.IO.MemoryStream(pngData);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelHeight = 128; // crisp enough for the ~118px square detail frame
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch { return null; }
        }
    }
}
