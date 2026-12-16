using System.Collections.Generic;
using KimchiBreaker.Core;
using NUnit.Framework;

namespace KimchiBreaker.Tests
{
    public class CharacterSelectionTests
    {
        const ulong Host = 0;

        static MatchEngine NewEngine() => new MatchEngine(Host, new MatchTimings(), new ScriptedRandom());

        [Test]
        public void Catalog_HasSixPlayableCharactersWithUniqueIds()
        {
            Assert.AreEqual(6, CharacterCatalog.PlayableCount);
            Assert.Greater(CharacterCatalog.PlayableCount, GameRules.MaxPlayers, "인원보다 캐릭터가 많아야 항상 고를 수 있다");
            var ids = new HashSet<string>();
            for (int i = 0; i < CharacterCatalog.PlayableCount; i++)
            {
                CharacterProfile info = CharacterCatalog.Get(i);
                Assert.IsTrue(ids.Add(info.Id));
                Assert.IsNotEmpty(info.DisplayName);
                Assert.That(info.Height, Is.InRange(1.2f, 2.0f));
            }

            Assert.IsFalse(ids.Contains(CharacterCatalog.Warrior.Id), "NPC 는 선택 목록에 없다");
        }

        [TestCase(-1)]
        [TestCase(6)]
        [TestCase(int.MaxValue)]
        public void Get_OutOfRange_FallsBackWithoutThrowing(int index)
        {
            Assert.IsFalse(CharacterCatalog.IsValid(index));
            Assert.AreSame(CharacterCatalog.Get(0), CharacterCatalog.Get(index));
        }

        [Test]
        public void NewPlayers_GetDistinctDefaultCharacters()
        {
            MatchEngine engine = NewEngine();
            for (ulong id = 0; id < GameRules.MaxPlayers; id++)
            {
                engine.TryAddPlayer(id, "p" + id, out PlayerRecord record);
                Assert.AreEqual(record.Seat, record.Character, "기본값은 좌석 번호와 같은 캐릭터");
            }
        }

        [Test]
        public void DefaultSkipsCharactersAlreadyTaken()
        {
            MatchEngine engine = NewEngine();
            engine.TryAddPlayer(Host, "host", out _);
            Assert.IsTrue(engine.TrySetCharacter(Host, 1));
            engine.TryAddPlayer(11, "guest", out PlayerRecord guest); // 좌석 1 → 1번은 이미 사용 중
            Assert.AreEqual(0, guest.Character);
        }

        [Test]
        public void Selection_IsUniqueFirstComeFirstServed()
        {
            MatchEngine engine = NewEngine();
            engine.TryAddPlayer(Host, "host", out _);
            engine.TryAddPlayer(11, "guest", out _);
            Assert.IsTrue(engine.TrySetCharacter(11, 5));
            Assert.IsFalse(engine.TrySetCharacter(Host, 5), "이미 고른 캐릭터");
            Assert.AreEqual(0, engine.FindPlayer(Host).Character);
            Assert.IsTrue(engine.TrySetCharacter(11, 5), "자기 캐릭터를 다시 고르는 것은 허용");
        }

        [Test]
        public void Selection_RejectsInvalidValuesUnknownPlayersAndNonLobby()
        {
            MatchEngine engine = NewEngine();
            engine.TryAddPlayer(Host, "host", out _);
            engine.TryAddPlayer(11, "guest", out _);
            engine.TrySetReady(11, true);
            uint revision = engine.Revision;
            Assert.IsFalse(engine.TrySetCharacter(11, -1));
            Assert.IsFalse(engine.TrySetCharacter(11, CharacterCatalog.PlayableCount));
            Assert.IsFalse(engine.TrySetCharacter(999, 3));
            Assert.AreEqual(revision, engine.Revision);

            Assert.AreEqual(StartError.None, engine.TryStartMatch(Host, 0.0));
            Assert.IsFalse(engine.TrySetCharacter(11, 3), "진행 중에는 바꿀 수 없다");
        }

        [Test]
        public void LeavingFreesTheCharacter()
        {
            MatchEngine engine = NewEngine();
            engine.TryAddPlayer(Host, "host", out _);
            engine.TryAddPlayer(11, "guest", out _);
            engine.TrySetCharacter(11, 4);
            engine.RemovePlayer(11, 0.0);
            Assert.IsTrue(engine.TrySetCharacter(Host, 4));
        }

        [Test]
        public void CharacterSurvivesReturningToLobby()
        {
            var timings = new MatchTimings { RoundIntroSeconds = 0, SettlementSeconds = 0, LotterySeconds = 0, ResultSeconds = 0, FinaleMinSeconds = 0 };
            var engine = new MatchEngine(Host, timings, new ScriptedRandom(), null, 1);
            engine.TryAddPlayer(Host, "host", out _);
            engine.TrySetCharacter(Host, 3);
            engine.TrySetSettings(Host, new MatchSettings(1, GameRules.MinRoundSeconds));
            engine.TryStartMatch(Host, 0.0);
            engine.Tick(0.0);
            engine.TryAwardKimchi(Host, 1);
            double now = 0.0;
            while (engine.Phase != MatchPhase.Finale)
            {
                now = engine.PhaseEndTime;
                engine.Tick(now);
            }

            Assert.IsTrue(engine.TryReturnToLobby(Host, now + 1));
            Assert.AreEqual(3, engine.FindPlayer(Host).Character);
        }
    }
}
