namespace Llano.Core;

// Decides which cooling choice the user's rules ask for. A program rule beats the battery choice.
public sealed class CoolingAutomation
{
    // Launchers and games often swap processes or restart. Wait before going back.
    private static readonly TimeSpan ReturnDelay = TimeSpan.FromSeconds(8);
    private uint process;
    private uint checkedForeground;
    private TimeSpan? closedAt;
    private CoolingChoice? dismissed;

    public string? ActiveProgram { get; private set; }

    public void Reset()
    {
        ForgetProgram();
        dismissed = null;
    }

    // The user picked something else. Leave it alone until the rules ask for a different choice, or for none.
    public void Dismiss(CoolingChoice choice) => dismissed = choice;

    // A renamed profile is still the same choice.
    public void RenameProfile(string from, string to)
    {
        if (dismissed?.Profile == from) dismissed = new(Profile: to);
    }

    private void ForgetProgram()
    {
        ActiveProgram = null;
        process = checkedForeground = 0;
        closedAt = null;
    }

    // programOf returns the executable file name of a process, or null once it has exited.
    public CoolingChoice? Evaluate(TimeSpan now, AppRule[] rules, CoolingChoice? batteryChoice, bool onBattery,
        uint foreground, Func<uint, string?> programOf)
    {
        var wanted = Match(now, rules, batteryChoice, onBattery, foreground, programOf);
        if (wanted != dismissed) dismissed = null;
        return dismissed is null ? wanted : null;
    }

    private CoolingChoice? Match(TimeSpan now, AppRule[] rules, CoolingChoice? batteryChoice, bool onBattery,
        uint foreground, Func<uint, string?> programOf)
    {
        AppRule? active = null;
        if (rules.Length == 0) ForgetProgram();
        else
        {
            // The name of a process never changes, so an unmatched window costs one lookup.
            if (foreground != 0 && foreground != process && foreground != checkedForeground)
            {
                checkedForeground = foreground;
                if (programOf(foreground) is { } name && Find(rules, name) is not null)
                {
                    ActiveProgram = name;
                    process = foreground;
                    closedAt = null;
                }
            }
            if (ActiveProgram is { } program)
            {
                active = Find(rules, program);
                if (string.Equals(programOf(process), program, StringComparison.OrdinalIgnoreCase)) closedAt = null;
                else closedAt ??= now;
                if (active is null || closedAt is { } closed && now - closed >= ReturnDelay)
                {
                    ForgetProgram();
                    active = null;
                }
            }
        }
        return active?.Choice ?? (onBattery ? batteryChoice : null);
    }

    // A changed rule can match the window that is already in front.
    public void RulesChanged() => checkedForeground = 0;

    private static AppRule? Find(AppRule[] rules, string program)
    {
        foreach (var rule in rules)
            if (rule.Program.Equals(program, StringComparison.OrdinalIgnoreCase)) return rule;
        return null;
    }
}
