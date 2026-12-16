using BuppaFes.UI;
using NUnit.Framework;

namespace BuppaFes.Tests
{
    /// <summary>
    /// The middle of the screen holds one big headline and one small line. The bomb, fever, wave
    /// clear, combo milestones and the boss warning often land in the same second.
    /// </summary>
    public class BannerQueueTests
    {
        static BannerRequest Big(string text, int priority, float seconds = 1.6f, float maxWait = 1f) => new BannerRequest
        {
            Text = text, Priority = priority, Size = BannerSize.Big, Seconds = seconds, CanShrink = true, MaxWait = maxWait,
        };

        static BannerRequest Small(string text, int priority, float seconds = 1.3f, float maxWait = 1f) => new BannerRequest
        {
            Text = text, Priority = priority, Size = BannerSize.Small, Seconds = seconds, CanShrink = true, MaxWait = maxWait,
        };

        [Test]
        public void AMoreImportantHeadlineTakesTheBigLineAndTheOldOneMovesToTheSmallLine()
        {
            var q = new BannerQueue();
            q.Show(Big("123 体撃破！！", BannerPriority.Bomb, 2.2f));
            q.Tick(0.3f);
            q.Show(Big("フィーバー！！", BannerPriority.Fever));

            Assert.AreEqual("フィーバー！！", q.Big.Request.Text);
            Assert.IsTrue(q.Small.Active);
            Assert.AreEqual("123 体撃破！！", q.Small.Request.Text);
            Assert.IsTrue(q.Small.Shrunk);
            Assert.LessOrEqual(q.Small.Length, BannerQueue.ShrunkSeconds, "what is left of it, but short");
        }

        [Test]
        public void ALessImportantHeadlineGoesToTheSmallLineWhileABigOneIsUp()
        {
            var q = new BannerQueue();
            q.Show(Big("フィーバー！！", BannerPriority.Fever));
            q.Show(Big("ウェーブクリア！", BannerPriority.WaveClear));

            Assert.AreEqual("フィーバー！！", q.Big.Request.Text, "fever keeps the big line");
            Assert.AreEqual("ウェーブクリア！", q.Small.Request.Text, "wave clear is shown small");
        }

        [Test]
        public void AMilestoneDuringABigHeadlineIsShownBesideItNotOnTopOfIt()
        {
            var q = new BannerQueue();
            q.Show(Big("フィーバー！！", BannerPriority.Fever));
            q.Show(Big("25 コンボ！", BannerPriority.Milestone));
            Assert.AreEqual("フィーバー！！", q.Big.Request.Text);
            Assert.AreEqual("25 コンボ！", q.Small.Request.Text);
        }

        [Test]
        public void TheSmallLineKeepsTheMoreImportantOfTwoAndTheOtherWaits()
        {
            var q = new BannerQueue();
            q.Show(Big("！！ボス襲来！！", BannerPriority.BossWarning));
            q.Show(Big("ウェーブクリア！", BannerPriority.WaveClear, maxWait: 3f));
            q.Show(Big("25 コンボ！", BannerPriority.Milestone, 1.4f, 0.6f));

            Assert.AreEqual("ウェーブクリア！", q.Small.Request.Text);
            Assert.AreEqual(1, q.WaitingCount, "the milestone waits");
        }

        [Test]
        public void StaleHeadlinesAreDroppedInsteadOfShownLate()
        {
            var q = new BannerQueue();
            q.Show(Big("！！ボス襲来！！", BannerPriority.BossWarning, 3f));
            q.Show(Big("ウェーブクリア！", BannerPriority.WaveClear, 3f));
            q.Show(Big("25 コンボ！", BannerPriority.Milestone, 1.4f, 0.6f));
            Assert.AreEqual(1, q.WaitingCount);

            for (int i = 0; i < 10; i++) q.Tick(0.1f);
            Assert.AreEqual(0, q.WaitingCount, "waited longer than it was worth");
            Assert.AreEqual("ウェーブクリア！", q.Small.Request.Text);
        }

        [Test]
        public void WaitingHeadlinesGoUpWhenASlotFreesMostImportantFirst()
        {
            var q = new BannerQueue();
            q.Show(Big("祭り爆弾！！", BannerPriority.Bomb, 0.5f));
            q.Show(Small("ショットガン!", BannerPriority.Weapon, 0.5f));
            q.Show(Big("ウェーブ 3", BannerPriority.WaveStart, 1.6f, 2f));     // shrinks: beats the weapon line
            Assert.AreEqual("ウェーブ 3", q.Small.Request.Text);
            q.Show(Small("時間切れ！", BannerPriority.Weapon, 1.3f, 2f));      // waits

            q.Tick(0.6f); // the bomb's line is done
            Assert.IsFalse(q.Big.Active, "a small line waiting does not take the big one");
            Assert.AreEqual(1, q.WaitingCount);
        }

        [Test]
        public void AtMostOneBigAndOneSmallHeadlineEvenWhenEverythingLandsAtOnce()
        {
            var q = new BannerQueue();
            q.Show(Big("123 体撃破！！", BannerPriority.Bomb, 2.2f));
            q.Show(Big("フィーバー！！", BannerPriority.Fever, 1.9f, 1.5f));
            q.Show(Big("ウェーブクリア！", BannerPriority.WaveClear, 1.6f, 0.8f));
            q.Show(Big("150 コンボ！", BannerPriority.Milestone + 1, 1.4f, 0.6f));
            q.Show(Big("！！ボス襲来！！", BannerPriority.BossWarning, 1.8f, 3f));
            q.Show(Small("ロケット!", BannerPriority.Weapon, 1.3f, 0.8f));

            Assert.AreEqual("！！ボス襲来！！", q.Big.Request.Text, "the boss warning wins");
            Assert.AreEqual("フィーバー！！", q.Small.Request.Text, "fever is still said, small");
            int shownBig = 0;
            for (int i = 0; i < 60; i++)
            {
                q.Tick(0.05f);
                if (q.Big.Active) shownBig++;
            }
            Assert.Greater(shownBig, 0);
            Assert.LessOrEqual(q.WaitingCount, 8);
        }

        [Test]
        public void NewsCutsShortASmallLineOnceItHasBeenRead()
        {
            var q = new BannerQueue();
            q.Show(Big("フィーバー！！", BannerPriority.Fever));
            q.Show(Big("ウェーブクリア！", BannerPriority.WaveClear, 1.6f, 2.5f));
            q.Show(Big("25 コンボ！", BannerPriority.Milestone, 1.4f, 0.9f));
            Assert.AreEqual("ウェーブクリア！", q.Small.Request.Text, "just up: the milestone waits");

            q.Tick(BannerQueue.MinRead + 0.05f);
            Assert.AreEqual("25 コンボ！", q.Small.Request.Text, "read: the milestone takes the small line");
        }

        [Test]
        public void ALeftoverIsReadBeforeNewsTakesItsLine()
        {
            var q = new BannerQueue();
            q.Show(Big("123 体撃破！！", BannerPriority.Bomb, 2.2f));
            q.Show(Big("フィーバー！！", BannerPriority.Fever));
            q.Show(Big("ウェーブクリア！", BannerPriority.WaveClear, 1.6f, 2.5f));
            Assert.AreEqual("123 体撃破！！", q.Small.Request.Text, "the kill count moved down and stays to be read");
            q.Tick(BannerQueue.MinRead + 0.05f);
            Assert.AreEqual("ウェーブクリア！", q.Small.Request.Text);
        }

        [Test]
        public void ClearEmptiesEverything()
        {
            var q = new BannerQueue();
            q.Show(Big("a", 1));
            q.Show(Big("b", 0));
            q.Show(Big("c", 0));
            q.Clear();
            Assert.IsFalse(q.Big.Active);
            Assert.IsFalse(q.Small.Active);
            Assert.AreEqual(0, q.WaitingCount);
        }
    }
}
