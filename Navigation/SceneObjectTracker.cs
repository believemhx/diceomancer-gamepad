using SmallGames;
using SmallGames.Fishing;
using TachiEDialogue;
using UI;
using UI.ManaCustomColor;

namespace DiceomancerGamepad.Navigation
{
    /// <summary>
    /// Zero-cost event-driven registry of active modal/scene objects,
    /// completely eliminating periodic FindObjectOfType full-scene scans.
    /// </summary>
    public static class SceneObjectTracker
    {
        public static MainMenu ActiveMainMenu;
        public static CreditsPanel Credits;
        public static ManaColorManager ManaColors;
        public static TutorialGameOverScreen TutorialResult;
        public static GameOverScreen ActiveGameOver;
        public static TachiEDialogueBuilder ActiveDialogue;
        public static FishingRod ActiveFishingRod;
        public static SmallGameCircleJudge ActiveCircleJudge;

        public static void ClearDeadRefs()
        {
            if (ActiveMainMenu == null) ActiveMainMenu = null;
            if (ActiveGameOver == null) ActiveGameOver = null;
            if (ActiveDialogue == null) ActiveDialogue = null;
            if (ActiveFishingRod == null) ActiveFishingRod = null;
            if (ActiveCircleJudge == null) ActiveCircleJudge = null;
        }
    }
}
