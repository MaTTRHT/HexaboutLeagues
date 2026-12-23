using Hexabout.Leagues.Domain;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hexabout.Leagues.Presentation
{
    /// <summary>
    /// Displays one leaderboard row. It only renders what it is given: sorting and ranking
    /// happen upstream, and this view never changes entry data.
    /// </summary>
    public class LeaderboardRow : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Image background;
        [SerializeField] private TMP_Text rankText;
        [SerializeField] private TMP_Text nameText;
        [SerializeField] private TMP_Text pointsText;
        [SerializeField] private GameObject youTag;

        [Header("Row theme")]
        [SerializeField] private Color normalBackground = new Color(0.15f, 0.17f, 0.21f);
        [SerializeField] private Color currentPlayerBackground = new Color(0.18f, 0.29f, 0.45f);

        public LeaderboardEntry Entry { get; private set; }

        /// <summary>Binds the row to an entry. <paramref name="rank"/> is 1-based.</summary>
        public void Bind(LeaderboardEntry entry, int rank)
        {
            Entry = entry;

            rankText.SetText("{0}", rank);
            nameText.SetText(entry.PlayerName);
            pointsText.SetText("{0}", entry.Points);

            // The current player is marked two ways so the distinction does not rely on color.
            youTag.SetActive(entry.IsCurrentPlayer);
            background.color = entry.IsCurrentPlayer ? currentPlayerBackground : normalBackground;
        }
    }
}
