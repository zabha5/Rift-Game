using System;
using UnityEngine;

namespace RIFT.Core
{
    /// <summary>
    /// Tracks player score, kills, and high score independently of UI and GameManager.
    /// </summary>
    public class ScoreManager : MonoBehaviour
    {
        public static ScoreManager Instance { get; private set; }

        public int CurrentScore { get; private set; }
        public int HighScore { get; private set; }
        public int TotalKills { get; private set; }

        public event Action<int, int> OnScoreChanged; // currentScore, delta

        private const string HighScoreKey = "RIFT_HighScore";

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            HighScore = PlayerPrefs.GetInt(HighScoreKey, 0);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void AddScore(int points, bool countAsKill = false)
        {
            if (points <= 0) return;

            CurrentScore += points;
            if (countAsKill) TotalKills++;

            if (CurrentScore > HighScore)
            {
                HighScore = CurrentScore;
                PlayerPrefs.SetInt(HighScoreKey, HighScore);
            }

            OnScoreChanged?.Invoke(CurrentScore, points);
        }

        public void ResetScore()
        {
            CurrentScore = 0;
            TotalKills = 0;
            OnScoreChanged?.Invoke(CurrentScore, 0);
        }
    }
}
