namespace QuestionableCreditsGuard;

public static class GuardPolicy
{
    public static bool ShouldPrevent(bool addonMatches, bool activeFlag, uint state, bool dataReady) =>
        addonMatches && activeFlag && (state is 1 or 2) && !dataReady;
}
