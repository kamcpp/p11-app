#if DEVELOPMENT_BUILD || UNITY_EDITOR
using UnityEngine;

public static class DevelopmentArgs
{
    public static string Arg(string name)
    {
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == name) return args[i + 1];
        // (iOS hands an app no arguments: there the same name without its dash, from the environment)
        return Application.isMobilePlatform ? System.Environment.GetEnvironmentVariable(name.TrimStart('-')) : null;
    }
}
#endif
