using System.Reflection;
using Avalonia;
using Avalonia.Controls;

namespace UsbHelper.App;

/// <summary>
/// Avalonia's layout and render time graphs, hidden without turning them off: turning them off empties them (owner
/// 2026-12-28). Each graph gets no size, so it draws nothing and goes on collecting. There is no public way, so this reads
/// Avalonia's internals; FrameMeterTests fails when an Avalonia update moves them.
/// </summary>
internal static class OverlayGraphs
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private static readonly string[] Names = ["LayoutTimeGraph", "RenderTimeGraph", "CompositorUpdateTimeGraph", "UpdateTimeGraph"];
    private static readonly Size Full = new(360, 64); // as Avalonia makes them

    public static void Show(Window window, bool shown)
    {
        var server = Server(window);
        foreach (var graph in Graphs(server))
        {
            Field(graph, "_size").SetValue(graph, shown ? Full : default);
        }
        Field(server, "_fullRedrawRequested").SetValue(server, true); // or what was drawn may stay on the screen
    }

    /// <summary>Empties the graphs by letting go of them, so new ones are made: the render thread may be writing to the
    /// old ones, which must not be reset under it.</summary>
    public static void Empty(Window window)
    {
        var server = Server(window);
        var overlays = Field(server, "_overlays").GetValue(server)!;
        foreach (var name in Names)
        {
            Field(overlays, "_" + char.ToLowerInvariant(name[0]) + name[1..]).SetValue(overlays, null);
        }
        Show(window, true);
    }

    /// <summary>The graphs, made now if nothing has been drawn yet; none where there is no font to draw them with.</summary>
    internal static IEnumerable<object> Graphs(Window window) => Graphs(Server(window));

    private static IEnumerable<object> Graphs(object server)
    {
        var overlays = Field(server, "_overlays").GetValue(server)!;
        return Names.Select(name => Property(overlays, name)).OfType<object>().ToList();
    }

    private static object Server(Window window) => Property(Property(Property(window, "Renderer")!, "CompositionTarget")!, "Server")!;

    // The most derived declaration wins: Avalonia hides some of these with "new".
    private static object? Property(object target, string name)
    {
        for (var type = target.GetType(); type != null; type = type.BaseType)
        {
            if (type.GetProperty(name, Any) is { } property)
            {
                return property.GetValue(target);
            }
        }
        throw new MissingMemberException(target.GetType().Name, name);
    }

    internal static FieldInfo Field(object target, string name)
    {
        for (var type = target.GetType(); type != null; type = type.BaseType)
        {
            if (type.GetField(name, Any) is { } field)
            {
                return field;
            }
        }
        throw new MissingFieldException(target.GetType().Name, name);
    }
}
