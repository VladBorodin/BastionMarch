using System;
using BastionMarch.Simulation.Crew;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Crew
{
    [TestFixture]
    public sealed class BrigadeTests
    {
        [Test]
        public void ConstructorCreatesBrigadeWithProvidedState()
        {
            Guid id = Guid.NewGuid();

            var brigade = new Brigade(
                id: id,
                number: 3,
                type: BrigadeType.Mechanic,
                currentPersonnel: 5,
                maximumPersonnel: 6,
                experience: 40,
                morale: 80,
                fatigue: 20,
                nickname: "Стальные руки");

            Assert.That(brigade.Id, Is.EqualTo(id));
            Assert.That(brigade.Number, Is.EqualTo(3));
            Assert.That(brigade.Type, Is.EqualTo(BrigadeType.Mechanic));

            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(5));
            Assert.That(brigade.MaximumPersonnel, Is.EqualTo(6));
            Assert.That(brigade.VacantPersonnelSlots, Is.EqualTo(1));

            Assert.That(brigade.Experience, Is.EqualTo(40));
            Assert.That(brigade.PeakExperience, Is.EqualTo(40));
            Assert.That(brigade.Morale, Is.EqualTo(80));
            Assert.That(brigade.Fatigue, Is.EqualTo(20));

            Assert.That(brigade.Nickname, Is.EqualTo("Стальные руки"));
            Assert.That(brigade.IsDisbanded, Is.False);
        }

        [Test]
        public void ConstructorRejectsCapacityBelowMinimum()
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new Brigade(
                    number: 1,
                    type: BrigadeType.Recruit,
                    currentPersonnel: 2,
                    maximumPersonnel: 2));
        }

        [Test]
        public void ConstructorRejectsCapacityAboveMaximum()
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new Brigade(
                    number: 1,
                    type: BrigadeType.Assault,
                    currentPersonnel: 12,
                    maximumPersonnel: 13));
        }

        [Test]
        public void CasualtiesReduceCurrentPersonnel()
        {
            var brigade = new Brigade(
                number: 2,
                type: BrigadeType.Gunner,
                currentPersonnel: 6,
                maximumPersonnel: 6,
                experience: 50);

            int actualCasualties =
                brigade.ApplyCasualties(2);

            Assert.That(actualCasualties, Is.EqualTo(2));
            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(4));
            Assert.That(brigade.Experience, Is.EqualTo(50));
            Assert.That(brigade.IsDisbanded, Is.False);
        }

        [Test]
        public void CasualtiesCannotReducePersonnelBelowZero()
        {
            var brigade = new Brigade(
                number: 4,
                type: BrigadeType.Signal,
                currentPersonnel: 3,
                maximumPersonnel: 4);

            int actualCasualties =
                brigade.ApplyCasualties(100);

            Assert.That(actualCasualties, Is.EqualTo(3));
            Assert.That(brigade.CurrentPersonnel, Is.Zero);
            Assert.That(brigade.IsDisbanded, Is.True);
        }

        [Test]
        public void WoundsRetainLivingPersonnelAndRosterCapacity()
        {
            var brigade = new Brigade(1, BrigadeType.Mechanic, 6, 6);
            Assert.That(brigade.HealthyPersonnel, Is.EqualTo(6));
            Assert.That(brigade.WorkCapablePersonnel, Is.EqualTo(6));
            brigade.ApplyWounds(2, 3);
            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(6));
            Assert.That(brigade.LightlyWoundedPersonnel, Is.EqualTo(2));
            Assert.That(brigade.SeverelyWoundedPersonnel, Is.EqualTo(3));
            Assert.That(brigade.HealthyPersonnel, Is.EqualTo(1));
            Assert.That(brigade.WorkCapablePersonnel, Is.EqualTo(3));
            Assert.That(brigade.VacantPersonnelSlots, Is.Zero);
            Assert.That(brigade.Reinforce(3), Is.Zero);
            Assert.That(brigade.IsDisbanded, Is.False);
        }

        [TestCase(-1, 0)]
        [TestCase(0, -1)]
        [TestCase(2, 2)]
        [TestCase(int.MaxValue, int.MaxValue)]
        public void InvalidWoundsAreAtomic(int light, int severe)
        {
            var brigade = new Brigade(1, BrigadeType.Mechanic, 6, 6);
            brigade.ApplyWounds(1, 2);
            Assert.Catch<ArgumentException>(() => brigade.ApplyWounds(light, severe));
            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(6));
            Assert.That(brigade.HealthyPersonnel, Is.EqualTo(3));
            Assert.That(brigade.LightlyWoundedPersonnel, Is.EqualTo(1));
            Assert.That(brigade.SeverelyWoundedPersonnel, Is.EqualTo(2));
        }

        [Test]
        public void SeverelyWoundedBrigadeStillExistsAndCanReceiveRecruits()
        {
            var brigade = new Brigade(1, BrigadeType.Mechanic, 3, 6, experience: 90);
            brigade.ApplyWounds(0, 3);
            Assert.That(brigade.WorkCapablePersonnel, Is.Zero);
            Assert.That(brigade.IsDisbanded, Is.False);
            Assert.That(brigade.HasVeteranTradition, Is.True);
            Assert.That(brigade.Reinforce(3), Is.EqualTo(3));
            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(6));
            Assert.That(brigade.HealthyPersonnel, Is.EqualTo(3));
            Assert.That(brigade.SeverelyWoundedPersonnel, Is.EqualTo(3));
            Assert.That(brigade.Experience, Is.EqualTo(45));
        }

        [TestCase(1, 2, 2, 1)]
        [TestCase(3, 0, 2, 1)]
        [TestCase(4, 0, 1, 1)]
        [TestCase(5, 0, 0, 1)]
        [TestCase(100, 0, 0, 0)]
        public void LegacyCasualtiesPreserveInjuryPartition(int requested, int healthy, int light, int severe)
        {
            var brigade = new Brigade(1, BrigadeType.Mechanic, 6, 6);
            brigade.ApplyWounds(2, 1);
            Assert.That(brigade.ApplyCasualties(requested), Is.EqualTo(Math.Min(requested, 6)));
            Assert.That(brigade.HealthyPersonnel, Is.EqualTo(healthy));
            Assert.That(brigade.LightlyWoundedPersonnel, Is.EqualTo(light));
            Assert.That(brigade.SeverelyWoundedPersonnel, Is.EqualTo(severe));
            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(healthy + light + severe));
            Assert.That(brigade.IsDisbanded, Is.EqualTo(healthy + light + severe == 0));
        }

        [TestCase(0, 0, 0, 2, 2, 2)]
        [TestCase(6, 0, 0, 0, 4, 2)]
        [TestCase(0, 6, 0, 0, 0, 6)]
        [TestCase(0, 0, 6, 0, 0, 0)]
        [TestCase(1, 2, 3, 0, 0, 3)]
        public void InjuryAssessmentPreservesLivingComposition(int light, int severe, int fatal,
            int healthyAfter, int lightAfter, int severeAfter)
        {
            var brigade = new Brigade(1, BrigadeType.Mechanic, 6, 6);
            brigade.ApplyWounds(2, 2);
            var result = CrewBrigadeInjuryAssessment.Assess(brigade, new CrewCasualtyCounts(light, severe, fatal));
            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(6));
            Assert.That(brigade.HealthyPersonnel, Is.EqualTo(2));
            Assert.That(brigade.LightlyWoundedPersonnel, Is.EqualTo(2));
            Assert.That(brigade.SeverelyWoundedPersonnel, Is.EqualTo(2));
            Assert.That(result.FatalHealthy + result.FatalLight + result.FatalSevere, Is.EqualTo(fatal));
            Assert.That(result.NewLightWounds + result.NewSevereWounds + result.WorsenedLightWounds +
                result.UnchangedInjuryOutcomes, Is.EqualTo(light + severe));
            brigade.ApplyInjuryAssessment(result);
            Assert.That(brigade.HealthyPersonnel, Is.EqualTo(healthyAfter));
            Assert.That(brigade.LightlyWoundedPersonnel, Is.EqualTo(lightAfter));
            Assert.That(brigade.SeverelyWoundedPersonnel, Is.EqualTo(severeAfter));
            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(6 - fatal));
            Assert.That(brigade.IsDisbanded, Is.EqualTo(fatal == 6));
        }

        [Test]
        public void LightOutcomeDoesNotHealSevereInjury()
        {
            var brigade = new Brigade(1, BrigadeType.Mechanic, 3, 3);
            brigade.ApplyWounds(0, 3);
            var result = CrewBrigadeInjuryAssessment.Assess(brigade, new CrewCasualtyCounts(3, 0, 0));
            brigade.ApplyInjuryAssessment(result);
            Assert.That(brigade.SeverelyWoundedPersonnel, Is.EqualTo(3));
            Assert.That(result.UnchangedInjuryOutcomes, Is.EqualTo(3));
            Assert.That(brigade.IsDisbanded, Is.False);
        }

        [TestCase(3, 0, 0, 1, 0, 0, 100, 4)]
        [TestCase(6, 0, 0, 1, 0, 0, 100, 2)]
        [TestCase(6, 0, 0, 0, 1, 0, 100, 5)]
        [TestCase(6, 0, 0, 0, 0, 1, 100, 10)]
        [TestCase(6, 6, 0, 0, 3, 0, 100, 10)]
        [TestCase(6, 0, 6, 3, 0, 0, 100, 0)]
        [TestCase(6, 0, 6, 0, 3, 0, 100, 0)]
        [TestCase(6, 0, 0, 0, 0, 1, 3, 3)]
        [TestCase(6, 0, 0, 0, 0, 6, 100, 0)]
        [TestCase(6, 0, 0, 1, 1, 1, 100, 17)]
        public void InjuryMoraleUsesActualTransitionsAndLivingProportion(int living, int lightBefore,
            int severeBefore, int light, int severe, int fatal, int morale, int expectedLoss)
        {
            var brigade = new Brigade(1, BrigadeType.Mechanic, living, living, morale: morale);
            brigade.ApplyWounds(lightBefore, severeBefore);
            var profile = new CrewCasualtyMoraleProfile(10, 30, 60);
            var result = CrewBrigadeInjuryAssessment.Assess(brigade,
                new CrewCasualtyCounts(light, severe, fatal), profile);
            Assert.That(result.IncludesMorale, Is.True);
            Assert.That(result.MoraleBefore, Is.EqualTo(morale));
            Assert.That(result.MoraleLoss, Is.EqualTo(expectedLoss));
            Assert.That(brigade.Morale, Is.EqualTo(morale));
            brigade.ApplyInjuryAssessment(result);
            Assert.That(brigade.Morale, Is.EqualTo(morale - expectedLoss));
            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(living - fatal));
            Assert.That(brigade.Fatigue, Is.Zero);
        }

        [TestCase(-1, 30, 60)]
        [TestCase(30, 10, 60)]
        [TestCase(10, 60, 30)]
        [TestCase(10, 30, 101)]
        public void MoraleProfileRejectsInvalidWeights(int light, int severe, int fatal)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new CrewCasualtyMoraleProfile(light, severe, fatal));
        }

        [Test]
        public void StaleMoraleSnapshotRejectsWholeTransitionButLegacySnapshotIgnoresMorale()
        {
            var brigade = new Brigade(1, BrigadeType.Mechanic, 6, 6);
            var outcomes = new CrewCasualtyCounts(0, 1, 1);
            var assessed = CrewBrigadeInjuryAssessment.Assess(brigade, outcomes,
                new CrewCasualtyMoraleProfile(10, 30, 60));
            var legacy = CrewBrigadeInjuryAssessment.Assess(brigade, outcomes);
            brigade.ChangeMorale(-1);
            Assert.Throws<InvalidOperationException>(() => brigade.ApplyInjuryAssessment(assessed));
            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(6));
            Assert.That(brigade.SeverelyWoundedPersonnel, Is.Zero);
            Assert.That(brigade.Morale, Is.EqualTo(99));
            brigade.ApplyInjuryAssessment(legacy);
            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(5));
            Assert.That(brigade.Morale, Is.EqualTo(99));
        }

        [Test]
        public void InjuryAssessmentRejectsExcessAndStaleOrForeignComposition()
        {
            var brigade = new Brigade(1, BrigadeType.Mechanic, 6, 6);
            Assert.Throws<ArgumentException>(() => CrewBrigadeInjuryAssessment.Assess(brigade,
                new CrewCasualtyCounts(2, 2, 3)));
            Assert.Throws<ArgumentException>(() => CrewBrigadeInjuryAssessment.Assess(brigade,
                new CrewCasualtyCounts(int.MaxValue, int.MaxValue, int.MaxValue)));
            var result = CrewBrigadeInjuryAssessment.Assess(brigade, new CrewCasualtyCounts(1, 0, 1));
            var other = new Brigade(2, BrigadeType.Mechanic, 6, 6);
            Assert.Throws<InvalidOperationException>(() => other.ApplyInjuryAssessment(result));
            brigade.ApplyWounds(1, 0);
            Assert.Throws<InvalidOperationException>(() => brigade.ApplyInjuryAssessment(result));
            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(6));
            Assert.That(brigade.LightlyWoundedPersonnel, Is.EqualTo(1));
            var fresh = CrewBrigadeInjuryAssessment.Assess(brigade, new CrewCasualtyCounts(0, 0, 1));
            brigade.ApplyInjuryAssessment(fresh);
            Assert.Throws<InvalidOperationException>(() => brigade.ApplyInjuryAssessment(fresh));
            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(5));
        }

        [Test]
        public void DisbandedBrigadeCannotBeReinforced()
        {
            var brigade = new Brigade(
                number: 5,
                type: BrigadeType.Mechanic,
                currentPersonnel: 3,
                maximumPersonnel: 6);

            brigade.ApplyCasualties(3);

            Assert.Throws<InvalidOperationException>(
                () => brigade.Reinforce(3));
        }

        [Test]
        public void ReinforcementIsLimitedByAvailableCapacity()
        {
            var brigade = new Brigade(
                number: 6,
                type: BrigadeType.Logistics,
                currentPersonnel: 4,
                maximumPersonnel: 6,
                experience: 30);

            int added =
                brigade.Reinforce(
                    requestedPersonnel: 10,
                    reinforcementExperience: 10);

            Assert.That(added, Is.EqualTo(2));
            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(6));
            Assert.That(brigade.VacantPersonnelSlots, Is.Zero);
        }

        [Test]
        public void RecruitReinforcementDilutesCurrentExperience()
        {
            var brigade = new Brigade(
                number: 7,
                type: BrigadeType.Mechanic,
                currentPersonnel: 3,
                maximumPersonnel: 6,
                experience: 90);

            brigade.Reinforce(
                requestedPersonnel: 3,
                reinforcementExperience: 0);

            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(6));
            Assert.That(brigade.Experience, Is.EqualTo(45));
            Assert.That(brigade.PeakExperience, Is.EqualTo(90));
        }

        [TestCase(1, 5, 0, 4, 100, 80)]
        [TestCase(3, 4, 79, 1, 82, 79)]
        [TestCase(3, 4, 79, 1, 83, 80)]
        public void ExperiencedReinforcementUpdatesPeakAndVeteranTradition(int living, int capacity,
            int experience, int requested, int recruitExperience, int expected)
        {
            var brigade = new Brigade(1, BrigadeType.Mechanic, living, capacity, experience: experience);

            Assert.That(brigade.Reinforce(requested, recruitExperience), Is.EqualTo(requested));
            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(living + requested));
            Assert.That(brigade.Experience, Is.EqualTo(expected));
            Assert.That(brigade.PeakExperience, Is.EqualTo(expected));
            Assert.That(brigade.HasVeteranTradition, Is.EqualTo(expected >= Brigade.VeteranExperienceThreshold));

            brigade.GainExperience(0);
            Assert.That(brigade.Experience, Is.EqualTo(expected));
            Assert.That(brigade.PeakExperience, Is.EqualTo(expected));
            Assert.That(brigade.HasVeteranTradition, Is.EqualTo(expected >= Brigade.VeteranExperienceThreshold));
        }

        [Test]
        public void ReinforcementPreservesWoundsAndNeverReducesPeak()
        {
            var brigade = new Brigade(1, BrigadeType.Mechanic, 3, 6, experience: 40);
            brigade.ApplyWounds(1, 1);
            Assert.That(brigade.Reinforce(3, 100), Is.EqualTo(3));
            Assert.That(brigade.Experience, Is.EqualTo(70));
            Assert.That(brigade.PeakExperience, Is.EqualTo(70));
            Assert.That(brigade.HealthyPersonnel, Is.EqualTo(4));
            Assert.That(brigade.LightlyWoundedPersonnel, Is.EqualTo(1));
            Assert.That(brigade.SeverelyWoundedPersonnel, Is.EqualTo(1));

            brigade.ApplyCasualties(3);
            Assert.That(brigade.Reinforce(3, 0), Is.EqualTo(3));
            Assert.That(brigade.Experience, Is.EqualTo(35));
            Assert.That(brigade.PeakExperience, Is.EqualTo(70));
            brigade.GainExperience(0);
            Assert.That(brigade.PeakExperience, Is.EqualTo(70));
        }

        [Test]
        public void ReinforcementWithoutAddedPersonnelDoesNotChangeExperienceHistory()
        {
            var brigade = new Brigade(1, BrigadeType.Mechanic, 3, 4, experience: 79);
            Assert.That(brigade.Reinforce(0, 100), Is.Zero);
            Assert.That(brigade.Experience, Is.EqualTo(79));
            Assert.That(brigade.PeakExperience, Is.EqualTo(79));
            Assert.That(brigade.HasVeteranTradition, Is.False);

            Assert.That(brigade.Reinforce(1, 79), Is.EqualTo(1));
            Assert.That(brigade.Reinforce(1, 100), Is.Zero);
            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(4));
            Assert.That(brigade.Experience, Is.EqualTo(79));
            Assert.That(brigade.PeakExperience, Is.EqualTo(79));
            Assert.That(brigade.HasVeteranTradition, Is.False);
        }

        [Test]
        public void VeteranTraditionSurvivesRecruitReinforcement()
        {
            var brigade = new Brigade(
                number: 8,
                type: BrigadeType.Gunner,
                currentPersonnel: 3,
                maximumPersonnel: 6,
                experience: 90,
                nickname: "Громовержцы");

            brigade.Reinforce(
                requestedPersonnel: 3,
                reinforcementExperience: 0);

            Assert.That(brigade.Experience, Is.EqualTo(45));
            Assert.That(brigade.PeakExperience, Is.EqualTo(90));

            Assert.That(
                brigade.HasVeteranTradition,
                Is.True);

            Assert.That(
                brigade.Nickname,
                Is.EqualTo("Громовержцы"));
        }

        [Test]
        public void VeteranTraditionEndsWhenBrigadeIsDisbanded()
        {
            var brigade = new Brigade(
                number: 9,
                type: BrigadeType.Assault,
                currentPersonnel: 4,
                maximumPersonnel: 12,
                experience: 85);

            brigade.ApplyCasualties(4);

            Assert.That(brigade.IsDisbanded, Is.True);

            Assert.That(
                brigade.HasVeteranTradition,
                Is.False);
        }

        [Test]
        public void ExperienceGainCanCreateVeteranTradition()
        {
            var brigade = new Brigade(
                number: 10,
                type: BrigadeType.Recruit,
                currentPersonnel: 6,
                maximumPersonnel: 6,
                experience: 70);

            brigade.GainExperience(15);

            Assert.That(brigade.Experience, Is.EqualTo(85));
            Assert.That(brigade.PeakExperience, Is.EqualTo(85));

            Assert.That(
                brigade.HasVeteranTradition,
                Is.True);
        }

        [Test]
        public void MoraleAndFatigueAreClampedToValidRange()
        {
            var brigade = new Brigade(
                number: 11,
                type: BrigadeType.Officer,
                currentPersonnel: 3,
                maximumPersonnel: 3,
                morale: 90,
                fatigue: 10);

            brigade.ChangeMorale(50);
            brigade.ChangeFatigue(-50);

            Assert.That(brigade.Morale, Is.EqualTo(100));
            Assert.That(brigade.Fatigue, Is.Zero);

            brigade.ChangeMorale(-200);
            brigade.ChangeFatigue(200);

            Assert.That(brigade.Morale, Is.Zero);
            Assert.That(brigade.Fatigue, Is.EqualTo(100));
        }

        [Test]
        public void ExperienceGainSaturatesBeforeNarrowingAndPreservesPeak()
        {
            var brigade = new Brigade(1, BrigadeType.Mechanic, 3, 6, experience: 1);
            brigade.GainExperience(int.MaxValue);
            Assert.That(brigade.Experience, Is.EqualTo(100));
            Assert.That(brigade.PeakExperience, Is.EqualTo(100));
            Assert.That(brigade.HasVeteranTradition, Is.True);

            brigade.GainExperience(int.MaxValue);
            Assert.That(brigade.Experience, Is.EqualTo(100));
            Assert.That(brigade.PeakExperience, Is.EqualTo(100));
            Assert.That(brigade.Reinforce(3, reinforcementExperience: 0), Is.EqualTo(3));
            Assert.That(brigade.Experience, Is.EqualTo(50));
            brigade.GainExperience(0);
            Assert.That(brigade.Experience, Is.EqualTo(50));
            Assert.That(brigade.PeakExperience, Is.EqualTo(100));
            Assert.That(brigade.HasVeteranTradition, Is.True);
        }

        [TestCase(-1)]
        [TestCase(int.MinValue)]
        public void NegativeExperienceGainDoesNotMutateStatistics(int amount)
        {
            var brigade = new Brigade(1, BrigadeType.Mechanic, 3, 3, experience: 70);
            Assert.Throws<ArgumentOutOfRangeException>(() => brigade.GainExperience(amount));
            Assert.That(brigade.Experience, Is.EqualTo(70));
            Assert.That(brigade.PeakExperience, Is.EqualTo(70));
        }

        [TestCase(int.MaxValue, 100, 100)]
        [TestCase(int.MinValue, 0, 0)]
        [TestCase(0, 40, 60)]
        public void SignedStatChangesClampBeforeNarrowing(int delta, int morale, int fatigue)
        {
            var brigade = new Brigade(1, BrigadeType.Mechanic, 3, 3,
                experience: 70, morale: 40, fatigue: 60);
            brigade.ChangeMorale(delta);
            brigade.ChangeFatigue(delta);
            Assert.That(brigade.Morale, Is.EqualTo(morale));
            Assert.That(brigade.Fatigue, Is.EqualTo(fatigue));
            Assert.That(brigade.Experience, Is.EqualTo(70));
            Assert.That(brigade.PeakExperience, Is.EqualTo(70));
        }

        [Test]
        public void NicknameIsTrimmed()
        {
            var brigade = new Brigade(
                number: 12,
                type: BrigadeType.Medical,
                currentPersonnel: 4,
                maximumPersonnel: 6);

            brigade.SetNickname("  Белые каски  ");

            Assert.That(
                brigade.Nickname,
                Is.EqualTo("Белые каски"));
        }
    }
}