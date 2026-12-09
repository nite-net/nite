using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jint;
using Nite.Dev;
using Nite.Esbuild;

namespace Nite.Tests;

/// <summary>
/// The AST Fast Refresh transform (experimental.fastRefresh), on real esbuild output, run in Jint
/// against stand-ins for React and the refresh runtime that record what gets registered and signed.
/// </summary>
[Trait("Category", "Integration")]
public class RefreshTransformTests : IAsyncLifetime
{
    private static readonly HttpClient Http = new();
    private EsbuildService _esbuild = null!;

    public async Task InitializeAsync() => _esbuild = new EsbuildService(await EsbuildBinary.EnsureAsync(Http));

    public async Task DisposeAsync() => await _esbuild.DisposeAsync();

    private const string ReactStub = """
        export function useState(v) { return [typeof v === "function" ? v() : v, () => {}]; }
        export function useReducer(r, v) { return [v, () => {}]; }
        export function useEffect() {}
        export function useMemo(f) { return f(); }
        export function useCallback(f) { return f; }
        export function useRef(v) { return { current: v }; }
        export function useContext(c) { return c.value; }
        export function createContext(value) { return { value, Provider: "provider" }; }
        export function memo(type) { return { $$typeof: "memo", type }; }
        export function forwardRef(render) { return { $$typeof: "forwardRef", render }; }
        """;

    private const string JsxStub = """
        export function jsxDEV(type, props) { return { type, props }; }
        export const Fragment = "fragment";
        """;

    // Mirrors react-refresh/runtime's createSignatureFunctionForTransform, recording instead of refreshing.
    private const string RuntimeStub = """
        export const registered = [];
        export const signed = [];
        export function register(type, id) { registered.push(id); }
        export function sig() {
          let savedType, hasCustomHooks, collected = false;
          return function (type, key, forceReset, getCustomHooks) {
            if (typeof key === "string") {
              if (!savedType) { savedType = type; hasCustomHooks = typeof getCustomHooks === "function"; }
              if (type != null && (typeof type === "function" || typeof type === "object")) {
                signed.push({ name: type.name || type.$$typeof || "?", key, forceReset: !!forceReset,
                  custom: getCustomHooks ? getCustomHooks().map(h => h.name) : [] });
              }
              return type;
            }
            if (!collected && hasCustomHooks) collected = true;
          };
        }
        """;

    private const string HooksStub = """
        export function useTodos() { return []; }
        export const store = { useStore() { return 1; } };
        """;

    private async Task<string> CompileAsync(string source, string file = "Widget.tsx")
    {
        var flags = NiteDevServer.TransformFlags(new NiteConfig(), "tsx", file, [], null);
        return (await _esbuild.TransformAsync(source, flags)).Code;
    }

    private sealed record Result(string Code, RefreshInfo Info, List<string> Registered, List<SignedType> Signed);

    private sealed record SignedType(string Name, string Key, bool ForceReset, List<string> Custom);

    private async Task<Result> RunAsync(string source, string call = "")
    {
        var compiled = await CompileAsync(source);
        var (code, info) = RefreshTransform.Apply(compiled, source, "Widget.tsx", "refresh-runtime")
            ?? throw new InvalidOperationException("Did not parse:\n" + compiled);

        var engine = new Engine();
        engine.Modules.Add("react", ReactStub);
        engine.Modules.Add("react/jsx-dev-runtime", JsxStub);
        engine.Modules.Add("refresh-runtime", RuntimeStub);
        engine.Modules.Add("hooks", HooksStub);
        engine.Modules.Add("widget", code);
        engine.Modules.Add("main", $$"""
            import * as widget from "widget";
            import { registered, signed } from "refresh-runtime";
            {{call}}
            export const result = JSON.stringify({ registered, signed });
            """);
        var json = engine.Modules.Import("main").Get("result").AsString();
        var parsed = JsonDocument.Parse(json).RootElement;
        var registered = parsed.GetProperty("registered").EnumerateArray().Select(e => e.GetString()!).ToList();
        var signed = parsed.GetProperty("signed").EnumerateArray().Select(e => new SignedType(
            e.GetProperty("name").GetString()!, e.GetProperty("key").GetString()!, e.GetProperty("forceReset").GetBoolean(),
            e.GetProperty("custom").EnumerateArray().Select(c => c.GetString()!).ToList())).ToList();
        return new Result(code, info, registered, signed);
    }

    private static string Hash(string key) => Convert.ToBase64String(SHA1.HashData(Encoding.UTF8.GetBytes(key)));

    [Fact]
    public async Task Registers_components_and_signs_their_hooks()
    {
        var result = await RunAsync("""
            import { useState } from "react";
            import { useTodos } from "hooks";
            function helper() { return 1; }
            export function Counter() {
              const [count, setCount] = useState(0);
              const todos = useTodos();
              return <button onClick={() => setCount(count + helper())}>{count}{todos.length}</button>;
            }
            export default function App() {
              return <Counter />;
            }
            """, "widget.Counter(); widget.default();");

        Assert.Equal(["Widget.tsx Counter", "Widget.tsx App"], result.Registered);
        var counter = Assert.Single(result.Signed);
        Assert.Equal("Counter", counter.Name);
        Assert.Equal(Hash("useState{[count, setCount](0)}\nuseTodos{todos}"), counter.Key);
        Assert.False(counter.ForceReset);
        Assert.Equal(["useTodos"], counter.Custom);
        Assert.True(result.Info.IsBoundary);
    }

    [Fact]
    public async Task Registers_the_function_inside_memo_and_forwardRef()
    {
        var result = await RunAsync("""
            import { memo, forwardRef, useState } from "react";
            export const Badge = memo(function Badge() { return <i />; });
            export const Field = forwardRef<HTMLInputElement, {}>((props, ref) => {
              const [value] = useState("");
              return <input ref={ref} value={value} />;
            });
            """, "widget.Field.render({}, null);");

        Assert.Equal(["Widget.tsx Badge$memo", "Widget.tsx Field$forwardRef", "Widget.tsx Badge", "Widget.tsx Field"],
            result.Registered.OrderBy(r => r.Contains('$') ? 0 : 1).ToList());
        // Babel signs both the inner function and the forwardRef call around it.
        Assert.Equal(["?", "forwardRef"], result.Signed.Select(s => s.Name));
        Assert.All(result.Signed, s => Assert.Equal(Hash("useState{[value](\"\")}"), s.Key));
        Assert.True(result.Info.IsBoundary);
    }

    [Fact]
    public async Task Registers_styled_components_used_as_elements()
    {
        var result = await RunAsync("""
            const styled = { button: (s: TemplateStringsArray) => function StyledButton() { return null; } };
            export const Button = styled.button`color: red;`;
            export function Toolbar() { return <Button />; }
            """);

        Assert.Contains("Widget.tsx Button", result.Registered);
        Assert.Contains("Widget.tsx Toolbar", result.Registered);
    }

    [Fact]
    public async Task Custom_hooks_get_their_own_signature()
    {
        var result = await RunAsync("""
            import { useState, useEffect } from "react";
            export function useCounter(start: number) {
              const [n, setN] = useState(start);
              useEffect(() => {}, [n]);
              return n;
            }
            export function Counter() {
              const n = useCounter(1);
              return <b>{n}</b>;
            }
            """);

        Assert.Equal(["useCounter", "Counter"], result.Signed.Select(s => s.Name));
        Assert.Equal(["useCounter"], result.Signed.Single(s => s.Name == "Counter").Custom);
        // A module that exports a hook is not a boundary: its importers must re-run.
        Assert.False(result.Info.IsBoundary);
    }

    [Fact]
    public async Task A_hook_that_is_not_in_scope_forces_a_remount()
    {
        var result = await RunAsync("""
            export function Panel({ useThing }: { useThing: () => number }) {
              const value = useThing();
              return <b>{value}</b>;
            }
            """);

        Assert.True(Assert.Single(result.Signed).ForceReset);
    }

    [Fact]
    public async Task A_hook_on_an_imported_object_is_a_custom_hook()
    {
        var result = await RunAsync("""
            import { store } from "hooks";
            export function Panel() {
              const value = store.useStore();
              return <b>{value}</b>;
            }
            """, "widget.Panel();");

        var panel = Assert.Single(result.Signed);
        Assert.False(panel.ForceReset);
        Assert.Equal(["useStore"], panel.Custom);
    }

    [Fact]
    public async Task The_refresh_reset_comment_forces_a_remount()
    {
        var result = await RunAsync("""
            // @refresh reset
            import { useState } from "react";
            export function Panel() {
              const [a] = useState(1);
              return <b>{a}</b>;
            }
            """);

        Assert.True(Assert.Single(result.Signed).ForceReset);
    }

    [Fact]
    public async Task Expression_bodied_arrows_are_signed_without_losing_parentheses()
    {
        var result = await RunAsync("""
            import { useState } from "react";
            export const useThing = () => ({ value: useState(0)[0] });
            export const Panel = () => <b>{useThing().value}</b>;
            """, "widget.Panel();");

        Assert.Equal(["useThing", "Panel"], result.Signed.Select(s => s.Name));
    }

    [Fact]
    public async Task Non_component_exports_make_the_module_propagate()
    {
        var result = await RunAsync("""
            export const API_URL = "/api";
            export function Widget() { return <i />; }
            """);

        Assert.Equal(["Widget.tsx Widget"], result.Registered);
        Assert.False(result.Info.IsBoundary);
    }

    [Fact]
    public async Task Anonymous_default_exports_register_under_esbuilds_name()
    {
        var result = await RunAsync("""
            export default () => <main />;
            """);

        Assert.Equal(["Widget.tsx Widget_default"], result.Registered);
        Assert.True(result.Info.IsBoundary);
    }

    [Fact]
    public async Task Transforms_modules_in_parallel()
    {
        // The dev server compiles modules concurrently at startup; a shared parser broke that.
        const string source = "import { useState } from \"react\";\nexport function A() { const [a] = useState(0); return <b>{a}</b>; }\n";
        var compiled = await CompileAsync(source);

        var results = await Task.WhenAll(Enumerable.Range(0, 64).Select(i =>
            Task.Run(() => RefreshTransform.Apply(compiled, source, $"m{i}.tsx", "refresh-runtime"))));

        Assert.All(results, r => Assert.True(r!.Value.Info.IsBoundary));
    }

    [Fact]
    public async Task A_module_without_components_is_left_alone()
    {
        var compiled = await CompileAsync("export const add = (a: number, b: number) => a + b;", "math.ts");

        var (code, info) = RefreshTransform.Apply(compiled, "", "math.ts", "refresh-runtime")!.Value;

        Assert.Equal(compiled, code);
        Assert.Same(RefreshInfo.None, info);
    }

    [Fact]
    public async Task Keeps_the_source_map_pointing_at_the_original_code()
    {
        const string source = """
            import { useState } from "react";
            export function Counter() {
              const [count] = useState(0);
              return <b>{count}</b>;
            }
            """;
        var compiled = await CompileAsync(source);
        var (code, _) = RefreshTransform.Apply(compiled, source, "Widget.tsx", "refresh-runtime")!.Value;

        // "useState(0)" maps to the same original line and column before and after the insertions.
        Assert.Equal(OriginalPosition(compiled, "useState(0)"), OriginalPosition(code, "useState(0)"));
        Assert.Equal(OriginalPosition(compiled, "return /*"), OriginalPosition(code, "return /*"));
    }

    /// <summary>The original (line, column) the source map gives for the first occurrence of <paramref name="needle"/>.</summary>
    private static (int Line, int Column) OriginalPosition(string code, string needle)
    {
        var offset = code.IndexOf(needle, StringComparison.Ordinal);
        var line = code[..offset].Count(c => c == '\n');
        var column = offset - (code.LastIndexOf('\n', offset - 1) + 1);
        var prefix = "//# sourceMappingURL=data:application/json;base64,";
        var map = JsonDocument.Parse(Convert.FromBase64String(code[(code.LastIndexOf(prefix, StringComparison.Ordinal) + prefix.Length)..].Trim()));
        var mappings = map.RootElement.GetProperty("mappings").GetString()!.Split(';');

        int sourceLine = 0, sourceColumn = 0;
        (int, int)? best = null;
        for (var l = 0; l <= line; l++)
        {
            var generated = 0;
            foreach (var segment in mappings[l].Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var fields = Vlq(segment);
                generated += fields[0];
                if (fields.Count >= 4)
                {
                    sourceLine += fields[2];
                    sourceColumn += fields[3];
                }
                if (l == line && generated <= column)
                {
                    best = (sourceLine, sourceColumn);
                }
            }
        }
        return best ?? throw new InvalidOperationException("No mapping.");
    }

    private static List<int> Vlq(string segment)
    {
        const string digits = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
        var values = new List<int>();
        int value = 0, shift = 0;
        foreach (var c in segment)
        {
            var digit = digits.IndexOf(c);
            value += (digit & 31) << shift;
            if ((digit & 32) != 0)
            {
                shift += 5;
                continue;
            }
            values.Add((value & 1) != 0 ? -(value >> 1) : value >> 1);
            value = shift = 0;
        }
        return values;
    }
}
