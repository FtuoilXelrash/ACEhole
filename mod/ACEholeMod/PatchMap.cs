using System.Reflection;

using HarmonyLib;

namespace ACEholeMod;

public record PatchUse(string Mod, string Kind, string Method, bool CanSkip);

public record PatchTarget(string Target, List<PatchUse> Patches);

public static class PatchMap
{
    public static List<PatchTarget> Read()
    {
        var targets = new List<PatchTarget>();

        foreach (var method in Harmony.GetAllPatchedMethods().ToList())
        {
            var info = Harmony.GetPatchInfo(method);
            if (info == null)
                continue;

            var uses = Describe(info.Prefixes, "Prefix")
                .Concat(Describe(info.Postfixes, "Postfix"))
                .Concat(Describe(info.Transpilers, "Transpiler"))
                .Concat(Describe(info.Finalizers, "Finalizer"))
                .ToList();

            if (uses.Count > 0)
                targets.Add(new PatchTarget(Name(method), uses));
        }

        return targets.OrderBy(t => t.Target).ToList();
    }

    private static IEnumerable<PatchUse> Describe(IEnumerable<Patch> patches, string kind)
    {
        return patches.Select(patch =>
        {
            var method = patch.PatchMethod;
            var mod = method.DeclaringType?.Assembly.GetName().Name ?? patch.owner;

            return new PatchUse(mod, kind, $"{method.DeclaringType?.Name}.{method.Name}",
                kind == "Prefix" && method.ReturnType == typeof(bool));
        });
    }

    private static string Name(MethodBase method)
    {
        var parameters = string.Join(", ", method.GetParameters().Select(p => p.ParameterType.Name));

        return $"{method.DeclaringType?.Name}.{method.Name}({parameters})";
    }
}
