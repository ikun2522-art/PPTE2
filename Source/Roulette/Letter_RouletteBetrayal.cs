using System.Collections.Generic;
using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    public class Letter_RouletteBetrayal : ChoiceLetter
    {
        public Pawn betrayer;
        public int startTick;

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                yield return new DiaOption("PPTE2_RouletteBetrayalStop".Translate())
                {
                    action = () =>
                    {
                        RouletteTracker.ChooseBetrayal(betrayer, startTick, true);
                        Find.LetterStack.RemoveLetter(this);
                    },
                    resolveTree = true
                };
                yield return new DiaOption("PPTE2_RouletteBetrayalAllow".Translate())
                {
                    action = () =>
                    {
                        RouletteTracker.ChooseBetrayal(betrayer, startTick, false);
                        Find.LetterStack.RemoveLetter(this);
                    },
                    resolveTree = true
                };
                if (lookTargets.IsValid()) yield return Option_JumpToLocationAndPostpone;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref betrayer, "betrayer");
            Scribe_Values.Look(ref startTick, "startTick", -1);
        }
    }

    public class Letter_RouletteBetrayalDisposition : ChoiceLetter
    {
        public Pawn betrayer;
        public Pawn executioner;

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                yield return new DiaOption("PPTE2_RouletteBetrayalExecute".Translate())
                {
                    action = () =>
                    {
                        RouletteTracker.ExecuteBetrayer(betrayer, executioner);
                        Find.LetterStack.RemoveLetter(this);
                    },
                    resolveTree = true
                };
                yield return new DiaOption("PPTE2_RouletteBetrayalSpare".Translate())
                {
                    action = () =>
                    {
                        Find.LetterStack.RemoveLetter(this);
                    },
                    resolveTree = true
                };
                if (lookTargets.IsValid()) yield return Option_JumpToLocationAndPostpone;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref betrayer, "betrayer");
            Scribe_References.Look(ref executioner, "executioner");
        }
    }
}
