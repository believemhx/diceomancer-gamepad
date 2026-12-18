using System.Collections.Generic;
using Card;
using Combat;
using DiceomancerGamepad.Core;
using DiceomancerGamepad.UI;
using RollNumber;
using UI;
using UnityEngine;
using Utilities.Audio;
using World;

namespace DiceomancerGamepad.Navigation
{
    /// <summary>
    /// Native Xbox navigation for Diceomancer's signature "Roll / Alter Any Number" mode.
    /// - D-Pad / Left Stick: 2D spatial jump across every valid, unblocked RNumber on screen
    /// - LB / RB (in battle): Pull hand cards up to center so their numbers can be altered!
    /// - A: Select / Roll the focused RNumber
    /// - B: Return pulled-up card, or cancel Roll Number mode
    /// </summary>
    public class RollNumberNavigator
    {
        private RNumber _focusedNumber;
        private int _pulledHandIndex = -1;

        public void Reset()
        {
            _focusedNumber = null;
            _pulledHandIndex = -1;
        }

        public void Update(XboxInputState input)
        {
            var rnm = RollNumberManager.Instance;
            if (rnm == null || !rnm.isInChoosingNumberMode)
            {
                Reset();
                return;
            }

            if (!ReflectionHelpers.IsRnmReady(rnm) || ReflectionHelpers.IsRnmSettingMenuShowing(rnm))
            {
                return;
            }

            bool inBattle = WorldManager.Instance != null && WorldManager.Instance.GetCampaignState() == CampaignState.InsideBattle;

            // LB / RB in battle: pull up a hand card to inspect & alter its numbers!
            if (inBattle && CardManager.Instance != null && CardManager.Instance.cardHand.Count > 0)
            {
                if (input.LBDown || input.RBDown)
                {
                    int handCount = CardManager.Instance.cardHand.Count;
                    int step = input.RBDown ? 1 : -1;
                    if (_pulledHandIndex < 0)
                        _pulledHandIndex = step > 0 ? 0 : handCount - 1;
                    else
                        _pulledHandIndex = (_pulledHandIndex + step + handCount) % handCount;

                    CardBase card = CardManager.Instance.cardHand[_pulledHandIndex];
                    if (card != null)
                    {
                        CardManager.Instance.PutCardUpToBeRolled(card);
                        AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                        // Snap focus onto one of the numbers on this pulled-up card if valid
                        _focusedNumber = FindFirstValidNumberOnCard(rnm, card) ?? _focusedNumber;
                    }
                }
            }

            // Gather all valid selectable RNumbers currently on screen
            List<RNumber> validNumbers = CollectValidRNumbers(rnm);

            if (validNumbers.Count == 0)
            {
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.SetPrompts(
                    new PromptEntry(XboxIcon.B, "取消改数")
                );
            }
            else
            {
                if (_focusedNumber == null || !validNumbers.Contains(_focusedNumber))
                {
                    _focusedNumber = SpatialNavigator.FindClosestToCenter(validNumbers, GetRNumberScreenPos);
                }

                if (input.NavPulse != Vector2Int.zero)
                {
                    RNumber next = SpatialNavigator.FindNext(validNumbers, _focusedNumber, input.NavPulse, GetRNumberScreenPos);
                    if (next != null && next != _focusedNumber)
                    {
                        _focusedNumber = next;
                        AudioManager.Instance?.PlaySFXOnce("RNumberHover");
                    }
                }

                if (_focusedNumber != null)
                {
                    ReflectionHelpers.SetRnmHighlighted(rnm, _focusedNumber);
                    Vector2 sp = GetRNumberScreenPos(_focusedNumber);
                    PromptHUD.Instance?.ShowFocusAtScreenPosCanvasSize(sp, new Vector2(82f, 70f), XboxIcon.A);
                }

                if (inBattle)
                {
                    PromptHUD.Instance?.SetPrompts(
                        new PromptEntry(XboxIcon.DPad, "切换数字"),
                        new PromptEntry(XboxIcon.A, "修改此数字"),
                        new PromptEntry(XboxIcon.LB, "查看手牌数字"),
                        new PromptEntry(XboxIcon.RB, "下张手牌"),
                        new PromptEntry(XboxIcon.B, _pulledHandIndex >= 0 ? "收回手牌/取消" : "取消改数")
                    );
                }
                else
                {
                    PromptHUD.Instance?.SetPrompts(
                        new PromptEntry(XboxIcon.DPad, "切换数字"),
                        new PromptEntry(XboxIcon.A, "修改此数字"),
                        new PromptEntry(XboxIcon.B, "取消改数")
                    );
                }
            }

            // A: Confirm & alter focused RNumber
            if (input.ADown && _focusedNumber != null && validNumbers.Contains(_focusedNumber))
            {
                ReflectionHelpers.SubmitRnmSelection(rnm, _focusedNumber);
                return;
            }

            // B: Return pulled card first, or cancel dice mode
            if (input.BDown)
            {
                if (_pulledHandIndex >= 0 && CardManager.Instance != null)
                {
                    CardManager.Instance.AllViewCardReturnToOriginPlace();
                    _pulledHandIndex = -1;
                    _focusedNumber = null;
                    AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                }
                else
                {
                    rnm.LeaveChooseRNumberWithoutDoingAnything();
                    AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                    Reset();
                }
            }
        }

        private List<RNumber> CollectValidRNumbers(RollNumberManager rnm)
        {
            var result = new List<RNumber>();
            var instruction = ReflectionHelpers.GetRnmInstruction(rnm);
            if (instruction == null || rnm.allRNumbers == null) return result;

            bool inBook = UIManager.Instance != null && UIManager.Instance.GetUIShowingMenuState() == UIShowingMenuState.Book;
            bool inBattle = WorldManager.Instance != null && WorldManager.Instance.GetCampaignState() == CampaignState.InsideBattle;

            foreach (RNumber rn in rnm.allRNumbers)
            {
                if (rn == null || !rn.IsRNumberActive() || !rn.IsVisible()) continue;
                if (!rn.FitRNumberRequirement(instruction.SetterRNumberConfig)) continue;
                if (inBook && !(rn.Owner is Collection.Rules.RuleDetail)) continue;

                // Mirror ChosenARNumber's battle card place filter (hand cards must be Viewed/pulled up first)
                if (rn.Owner is CardBase cb)
                {
                    if (inBattle && cb.GetCardPlace() != CardPlace.Viewed) continue;
                }

                if (ReflectionHelpers.IsRNumberBlocked(rnm, rn)) continue;
                if (rnm.IsSelectedRNumberValidOption != null && !rnm.IsSelectedRNumberValidOption(rn)) continue;

                Vector2 sp = GetRNumberScreenPos(rn);
                if (sp.x < -10f || sp.x > Screen.width + 10f || sp.y < -10f || sp.y > Screen.height + 10f) continue;

                result.Add(rn);
            }

            return result;
        }

        private RNumber FindFirstValidNumberOnCard(RollNumberManager rnm, CardBase card)
        {
            if (card == null || card.rollableNumbers == null) return null;
            var valid = CollectValidRNumbers(rnm);
            foreach (var rn in card.rollableNumbers)
            {
                if (valid.Contains(rn)) return rn;
            }
            return null;
        }

        private static Vector2 GetRNumberScreenPos(RNumber rn)
        {
            if (rn == null) return Vector2.zero;
            Vector3 pos = rn.numberText != null ? rn.GetRNumberCenterPos() : rn.transform.position;
            return SpatialNavigator.WorldToScreen(pos);
        }
    }
}
