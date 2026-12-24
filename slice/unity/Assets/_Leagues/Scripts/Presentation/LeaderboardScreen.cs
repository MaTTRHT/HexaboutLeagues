using System;
using System.Threading;
using Hexabout.Leagues.Application;
using Hexabout.Leagues.Domain;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hexabout.Leagues.Presentation
{
    /// <summary>
    /// Binds presenter state to uGUI views. It renders what the presenter exposes and forwards
    /// button clicks; it contains no sorting, ranking or state-decision logic.
    /// Scene references are resolved by stable paths under this object (built in Stage 2).
    /// </summary>
    public class LeaderboardScreen : MonoBehaviour
    {
        private const string BoardPath = "SafeArea/BoardArea";
        private const string ContentPath = BoardPath + "/LeaderboardList/Viewport/Content";

        [Header("Wired from the scene in Awake")]
        [SerializeField] private RectTransform content;
        [SerializeField] private GameObject loadingView;
        [SerializeField] private GameObject emptyView;
        [SerializeField] private GameObject errorView;
        [SerializeField] private GameObject listObject;
        [SerializeField] private Button refreshButton;
        [SerializeField] private Button finishMatchButton;
        [SerializeField] private TMP_Text errorText;
        [SerializeField] private TMP_Text reportStatusText;

        private LeaderboardPresenter presenter;
        private IMatchReporter reporter;
        private LeaderboardRow[] rows;
        private CancellationTokenSource lifetimeCts;

        private static readonly string NoReportText = "No mock report submitted";
        private static readonly string SimulationNote = " (simulation, no request sent)";

        private void Awake()
        {
            if (content == null)
            {
                ResolveSceneReferences();
            }

            rows = content.GetComponentsInChildren<LeaderboardRow>(true);
        }

        private void OnEnable()
        {
            lifetimeCts = new CancellationTokenSource();
        }

        private void OnDisable()
        {
            lifetimeCts?.Cancel();
            lifetimeCts?.Dispose();
            lifetimeCts = null;
        }

        /// <summary>
        /// Cancelled when the screen is disabled. Work started outside this component (the initial
        /// load) must pass it so leaving the screen cancels the fetch.
        /// </summary>
        public CancellationToken LifetimeToken => lifetimeCts != null ? lifetimeCts.Token : new CancellationToken(canceled: true);

        /// <summary>Called by the bootstrapper once, before the first render.</summary>
        public void Bind(LeaderboardPresenter presenter, IMatchReporter reporter)
        {
            this.presenter = presenter;
            this.reporter = reporter;

            refreshButton.onClick.AddListener(HandleRefreshClicked);
            finishMatchButton.onClick.AddListener(HandleFinishMatchClicked);

            if (reportStatusText != null)
            {
                reportStatusText.SetText(NoReportText);
            }

            this.presenter.StateChanged += Render;
            Render();
        }

        private void Render()
        {
            bool loading = presenter.State == LeaderboardState.Loading;

            // Exactly one board view is active; Loading/Empty/Error hide the list so no stale rows show.
            listObject.SetActive(presenter.HasVisibleRows);
            loadingView.SetActive(loading);
            emptyView.SetActive(presenter.State == LeaderboardState.Empty);
            errorView.SetActive(presenter.State == LeaderboardState.Error);
            errorText.SetText(presenter.Error);

            if (presenter.HasVisibleRows)
            {
                BindRows();
            }

            // The button rests while the board is loading; the presenter additionally rejects
            // clicks that arrive while a load is still in flight.
            refreshButton.interactable = presenter.State != LeaderboardState.Loading;
        }

        private void BindRows()
        {
            var visible = presenter.Rows;
            for (int i = 0; i < rows.Length; i++)
            {
                bool used = i < visible.Count;
                rows[i].gameObject.SetActive(used);
                if (used)
                {
                    rows[i].Bind(visible[i].Entry, visible[i].Rank);
                }
            }
        }

        // async void: unavoidable Unity event boundary (conventions §4).
        private async void HandleRefreshClicked()
        {
            if (lifetimeCts == null)
            {
                return;
            }

            await presenter.TryRefreshAsync(lifetimeCts.Token);
        }

        private async void HandleFinishMatchClicked()
        {
            if (lifetimeCts == null || reporter == null || reportStatusText == null)
            {
                return;
            }

            try
            {
                MockReportStatus status = await reporter.SubmitAsync(lifetimeCts.Token);
                reportStatusText.SetText(MapStatus(status) + SimulationNote);
            }
            catch (System.OperationCanceledException)
            {
                // Screen disabled mid-click; nothing to display.
            }
        }

        private static string MapStatus(MockReportStatus status)
        {
            return status switch
            {
                MockReportStatus.Pending => "Mock result pending",
                MockReportStatus.Submitted => "Mock result submitted",
                _ => "Mock submission failed"
            };
        }

        private void ResolveSceneReferences()
        {
            Transform board = transform.Find(BoardPath);
            content = (RectTransform)transform.Find(ContentPath);
            listObject = transform.Find(BoardPath + "/LeaderboardList").gameObject;
            loadingView = board.Find("LoadingView").gameObject;
            emptyView = board.Find("EmptyView").gameObject;
            errorView = board.Find("ErrorView").gameObject;
            errorText = board.Find("ErrorView/Message").GetComponent<TMP_Text>();

            refreshButton = transform.Find("SafeArea/Header/RefreshButton").GetComponent<Button>();
            finishMatchButton = transform.Find("SafeArea/Footer/FinishMatchButton").GetComponent<Button>();
            reportStatusText = transform.Find("SafeArea/Footer/ReportStatusText").GetComponent<TMP_Text>();

            if (content == null || loadingView == null || emptyView == null || errorView == null
                || refreshButton == null || finishMatchButton == null || reportStatusText == null || errorText == null)
            {
                Debug.LogError("LeaderboardScreen could not resolve its scene references; check the hierarchy paths.");
            }
        }
    }
}
