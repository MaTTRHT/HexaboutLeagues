using System;
using System.Threading;
using Hexabout.Leagues.Application;
using Hexabout.Leagues.Domain;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Random = System.Random;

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
        [SerializeField] private Button resetQueueButton;
        [SerializeField] private TMP_Text reportQueueText;

        private LeaderboardPresenter presenter;
        private MatchReportQueue reportQueue;
        private LeaderboardRow[] rows;
        private CancellationTokenSource lifetimeCts;
        private readonly Random random = new Random();

        private static readonly string NoReportText = "No match played yet";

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

            if (reportQueue != null)
            {
                reportQueue.Settled -= HandleReportSettled;
            }
        }

        /// <summary>
        /// Cancelled when the screen is disabled. Work started outside this component (the initial
        /// load) must pass it so leaving the screen cancels the fetch.
        /// </summary>
        public CancellationToken LifetimeToken => lifetimeCts != null ? lifetimeCts.Token : new CancellationToken(canceled: true);

        /// <summary>Called by the bootstrapper once, before the first render.</summary>
        public void Bind(LeaderboardPresenter presenter, MatchReportQueue reportQueue)
        {
            this.presenter = presenter;
            this.reportQueue = reportQueue;

            refreshButton.onClick.AddListener(HandleRefreshClicked);
            finishMatchButton.onClick.AddListener(HandleFinishMatchClicked);
            resetQueueButton.onClick.AddListener(HandleResetQueueClicked);

            if (reportStatusText != null)
            {
                reportStatusText.SetText(NoReportText);
            }

            if (reportQueue != null)
            {
                reportQueue.Settled += HandleReportSettled;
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

        // Development entry point: a random win or loss, queued and sent by MatchReportQueue.
        private void HandleFinishMatchClicked()
        {
            if (reportQueue == null || reportStatusText == null)
            {
                return;
            }

            bool won = random.Next(2) == 0;
            string outcome = won ? MatchOutcome.Win : MatchOutcome.Loss;

            try
            {
                // The queue stamps the signed-in identity as the owner; points are never sent.
                reportQueue.Enqueue(new MatchReportEntry
                {
                    ReportId = Guid.NewGuid().ToString("N"),
                    MatchId = "m-" + Guid.NewGuid().ToString("N"),
                    OpponentId = "p-opponent-fake",
                    Outcome = outcome,
                    FinishedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture),
                });

                reportStatusText.SetText(won ? "You won. Report queued." : "You lost. Report queued.");
            }
            catch (ArgumentException e)
            {
                Debug.LogError("Could not queue the match report: " + e.Message);
                reportStatusText.SetText("Could not queue the report.");
            }
        }
        
        // Development entry point: a random win or loss, queued and sent by MatchReportQueue.
        private void HandleResetQueueClicked()
        {
            reportQueue.Reset();
        }

        // 7b: once the queued report settles, the same status line updates.
        private void HandleReportSettled(MatchReportSettlement settlement)
        {
            if (reportStatusText == null)
            {
                return;
            }

            switch (settlement.Kind)
            {
                case MatchReportSettlementKind.Recorded:
                    // Only the server-computed weekly total is known here; the per-match delta is not.
                    reportStatusText.SetText("Report recorded (weekly total " + settlement.TotalPoints + " pts).");
                    break;
                case MatchReportSettlementKind.AlreadyRecorded:
                    reportStatusText.SetText("Report already recorded; nothing recounted.");
                    break;
                default:
                    reportStatusText.SetText("Report refused: " + settlement.Reason + ".");
                    break;
            }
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
            resetQueueButton = transform.Find("SafeArea/Footer/ResetQueueButton").GetComponent<Button>();
            reportQueueText = transform.Find("SafeArea/Footer/ReportQueueText").GetComponent<TMP_Text>();

            if (content == null || loadingView == null || emptyView == null || errorView == null
                || refreshButton == null || finishMatchButton == null || reportStatusText == null || errorText == null)
            {
                Debug.LogError("LeaderboardScreen could not resolve its scene references; check the hierarchy paths.");
            }
        }
    }
}
