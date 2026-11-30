using System.Reflection;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;

namespace EstrichOne.Api.Tests.Support;

/// <summary>
/// Gibt nach einem Test die Endpunkt-Ratenbegrenzer der ASP.NET-Core-Middleware frei.
/// <para>
/// <c>RateLimitingMiddleware</c> legt für die Richtlinien (<c>RequireRateLimiting</c>) einen
/// <c>PartitionedRateLimiter</c> mit eigenem Zeitgeber an und gibt ihn nie frei. Der Zeitgeber läuft nach dem Ende des
/// Hosts weiter und hält über den erfassten ExecutionContext (HostFactoryResolver) und das Feld <c>_next</c> der
/// Middleware den gesamten Host fest: Endpunkte mit ihren übersetzten Delegaten (DynamicMethod), Dienste, EF-Modell.
/// Gemessen waren das rund 11 MB je Test, die nie freigegeben wurden; über einen Volllauf mit über 600 Hosts wuchs der
/// Speicher auf mehrere GB, Speicherbereinigung und JIT wurden mit jedem Test langsamer (Lauf von 16 auf über 100 Minuten).
/// Im Produktivbetrieb gibt es einen Host je Prozess, dort ist das ohne Folgen.
/// </para>
/// <para>
/// Die Middleware ist intern; sie wird über die Kette der RequestDelegate-Ziele ab dem TestServer gesucht. Findet sich
/// nichts (andere ASP.NET-Core-Version), bleibt es beim bisherigen Verhalten; der Test in
/// <c>Hosting/TestHostCleanupTests</c> fällt dann auf.
/// </para>
/// </summary>
internal static class RateLimiterCleanup
{
    private const string MiddlewareTypeName = "Microsoft.AspNetCore.RateLimiting.RateLimitingMiddleware";
    private const int MaxVisited = 20_000;

    /// <summary>Gibt die Begrenzer frei und liefert deren Anzahl.</summary>
    public static async Task<int> ReleaseAsync(TestServer server)
    {
        var released = 0;
        foreach (var middleware in FindMiddleware(server))
        {
            foreach (var field in InstanceFields(middleware.GetType()))
            {
                if (field.GetValue(middleware) is RateLimiter limiter)
                {
                    await limiter.DisposeAsync();
                    released++;
                }
                else if (field.GetValue(middleware) is IAsyncDisposable disposable
                         && field.FieldType.Namespace == typeof(RateLimiter).Namespace)
                {
                    await disposable.DisposeAsync();
                    released++;
                }
            }
        }

        return released;
    }

    private static List<object> FindMiddleware(TestServer server)
    {
        var found = new List<object>();
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var queue = new Queue<object>();
        queue.Enqueue(server);
        while (queue.Count > 0 && visited.Count < MaxVisited)
        {
            var current = queue.Dequeue();
            if (!visited.Add(current))
            {
                continue;
            }

            var type = current.GetType();
            if (type.FullName == MiddlewareTypeName)
            {
                found.Add(current);
                continue;
            }

            if (current is Delegate @delegate)
            {
                foreach (var inner in @delegate.GetInvocationList())
                {
                    if (inner.Target is { } target && Follow(target.GetType()))
                    {
                        queue.Enqueue(target);
                    }
                }

                continue;
            }

            foreach (var field in InstanceFields(type))
            {
                if (field.FieldType.IsValueType || field.FieldType == typeof(string))
                {
                    continue;
                }

                if (field.GetValue(current) is { } value && Follow(value.GetType()))
                {
                    queue.Enqueue(value);
                }
            }
        }

        return found;
    }

    /// <summary>Nur die Middleware-Kette verfolgen, nicht Dienste, Optionen oder Endpunkte.</summary>
    private static bool Follow(Type type) =>
        typeof(Delegate).IsAssignableFrom(type)
        || InstanceFields(type).Any(field => field.FieldType == typeof(RequestDelegate))
        || type.Name.Contains("DisplayClass", StringComparison.Ordinal)
        || type.Name.Contains("Middleware", StringComparison.Ordinal)
        || type.FullName == MiddlewareTypeName
        || type.Namespace is "Microsoft.AspNetCore.TestHost" or "Microsoft.AspNetCore.Hosting"
        || (type.Namespace?.StartsWith("Microsoft.AspNetCore.Builder", StringComparison.Ordinal) ?? false);

    private static IEnumerable<FieldInfo> InstanceFields(Type type)
    {
        for (var current = type; current is not null && current != typeof(object); current = current.BaseType)
        {
            foreach (var field in current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                yield return field;
            }
        }
    }
}
