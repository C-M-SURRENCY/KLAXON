using System.Collections;
using Klaxon.Acoustics;
using Klaxon.BombDolly;
using Klaxon.Core;
using Klaxon.Items;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Klaxon.Tests.PlayMode
{
    public sealed class BombDollyPlayModeTests
    {
        private GameObject _root;
        private BombDollyController _dolly;

        [SetUp]
        public void SetUp()
        {
            AcousticBus.ClearHistory();
            _root = new GameObject("TestDolly");
            _dolly = _root.AddComponent<BombDollyController>();
            _dolly.SetPassiveHeatEnabled(false);

            DollyHandleAnchor[] handles = new DollyHandleAnchor[4];
            for (int i = 0; i < 4; i++)
            {
                GameObject hObj = new GameObject($"Handle_{i}");
                hObj.transform.SetParent(_root.transform, false);
                DollyHandleAnchor anchor = hObj.AddComponent<DollyHandleAnchor>();
                anchor.Configure(_dolly, (HandleId)i);
                handles[i] = anchor;
            }

            _dolly.SetHandles(handles);
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null)
            {
                Object.Destroy(_root);
            }
        }

        [UnityTest]
        public IEnumerator Dolly_4Handles_FasterAndMoreStableThan_1Handle()
        {
            GripScalingProfile oneHand = BombDollyController.GetGripScalingProfile(1);
            GripScalingProfile fourHands = BombDollyController.GetGripScalingProfile(4);

            Assert.Greater(fourHands.MaxSpeedMult, oneHand.MaxSpeedMult);
            Assert.Greater(fourHands.LinearForceMult, oneHand.LinearForceMult);
            Assert.Greater(fourHands.BalanceStabilityMult, oneHand.BalanceStabilityMult);
            Assert.Less(fourHands.SwayTorqueAmpNm, oneHand.SwayTorqueAmpNm);

            // Push with 1 handle
            Assert.IsTrue(_dolly.TryAttachHandle(0, 100));
            for (int step = 0; step < 30; step++)
            {
                Vector3 anchorPos = _dolly.Handles[0].CurrentAnchorWorldPosition;
                _dolly.SetHandleTargetWorldPos(0, anchorPos + Vector3.forward * 0.8f);
                yield return new WaitForFixedUpdate();
            }

            float speed1Hand = _dolly.CurrentSpeedMps;
            _dolly.ResetDolly();

            // Push with 4 handles
            for (int i = 0; i < 4; i++)
            {
                Assert.IsTrue(_dolly.TryAttachHandle(i, (ulong)(200 + i)));
            }

            for (int step = 0; step < 30; step++)
            {
                for (int i = 0; i < 4; i++)
                {
                    Vector3 anchorPos = _dolly.Handles[i].CurrentAnchorWorldPosition;
                    _dolly.SetHandleTargetWorldPos(i, anchorPos + Vector3.forward * 0.8f);
                }

                yield return new WaitForFixedUpdate();
            }

            float speed4Hands = _dolly.CurrentSpeedMps;
            Assert.Greater(speed4Hands, speed1Hand);
        }

        [UnityTest]
        public IEnumerator Dolly_ExceedingDropTilt_TransitionsToDroppedAndAddsHeat15()
        {
            Assert.IsTrue(_dolly.TryAttachHandle(0, 1));
            float startHeat = _dolly.HeatPct;
            float startIntegrity = _dolly.IntegrityHp;

            // Tilt beyond DOLLY_DROP_TILT_DEG (35°)
            _dolly.transform.rotation = Quaternion.Euler(0f, 0f, GameConstants.DOLLY_DROP_TILT_DEG + 5f);
            yield return new WaitForFixedUpdate();

            Assert.AreEqual(DollyState.Dropped, _dolly.State);
            Assert.AreEqual(0, _dolly.ActiveGripCount);
            Assert.AreEqual(1, _dolly.DropCount);
            Assert.AreEqual(startHeat + GameConstants.DROP_HEAT_PENALTY, _dolly.HeatPct, 0.05f);
            Assert.AreEqual(startIntegrity - GameConstants.DROP_INTEGRITY_DAMAGE, _dolly.IntegrityHp, 0.05f);
        }

        [UnityTest]
        public IEnumerator Dolly_WallScrape_AddsHeat8AndEmitsAcousticEvent()
        {
            bool heardScrape = false;
            void Listener(AcousticEvent evt)
            {
                if (evt.Id == AcousticEventId.ACT_DOLLY_WALL_SCRAPE)
                {
                    heardScrape = true;
                }
            }

            AcousticBus.OnEventEmitted += Listener;
            float startHeat = _dolly.HeatPct;
            float startIntegrity = _dolly.IntegrityHp;

            _dolly.TriggerWallScrape(1.0f, _dolly.transform.position + Vector3.right * 0.55f);
            yield return null;
            AcousticBus.OnEventEmitted -= Listener;

            Assert.IsTrue(heardScrape);
            Assert.AreEqual(startHeat + GameConstants.WALL_SCRAPE_HEAT_PENALTY, _dolly.HeatPct, 0.05f);
            Assert.AreEqual(startIntegrity - GameConstants.SCRAPE_INTEGRITY_DAMAGE, _dolly.IntegrityHp, 0.05f);
        }

        [UnityTest]
        public IEnumerator Canteen_ReducesHeat25_SpawnsSteam_RefillsAtPipe3s()
        {
            _dolly.SetDebugHeat(60f);
            GameObject canteenObj = new GameObject("TestCanteen");
            CanteenItem canteen = canteenObj.AddComponent<CanteenItem>();

            bool used = canteen.UseOnBomb(_dolly);
            Assert.IsTrue(used);
            Assert.AreEqual(35f, _dolly.HeatPct, 0.05f);
            Assert.AreEqual(CanteenState.Empty, canteen.State);
            Assert.IsNotNull(canteen.LastSteamCloud);
            Assert.IsNotNull(canteen.LastPuddle);

            GameObject pipeObj = new GameObject("TestPipe");
            LeakingPipe pipe = pipeObj.AddComponent<LeakingPipe>();
            PlayerContext ctx = new PlayerContext(1, canteenObj, canteenObj.transform) { EquippedItem = canteen };

            pipe.OnInteractStart(ctx);
            Assert.AreEqual(LeakingPipeState.Refilling, pipe.State);

            float elapsed = 0f;
            while (elapsed < GameConstants.PIPE_REFILL_HOLD_SEC + 0.1f)
            {
                pipe.OnInteractTick(ctx, 0.5f);
                elapsed += 0.5f;
                yield return null;
            }

            Assert.AreEqual(CanteenState.Full, canteen.State);
            Assert.AreEqual(LeakingPipeState.Active, pipe.State);

            if (canteen.LastSteamCloud != null) Object.Destroy(canteen.LastSteamCloud.gameObject);
            if (canteen.LastPuddle != null) Object.Destroy(canteen.LastPuddle.gameObject);
            Object.Destroy(canteenObj);
            Object.Destroy(pipeObj);
        }
    }
}
