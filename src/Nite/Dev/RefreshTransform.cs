using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Acornima;
using Acornima.Ast;

namespace Nite.Dev;

/// <summary>
/// React Fast Refresh the way React's own Babel plugin (<c>react-refresh/babel</c>) does it, run
/// on esbuild's output with Acornima (the parser Jint already ships) instead of on the source with
/// Babel. It registers every component (including the function inside <c>memo</c>,
/// <c>forwardRef</c> and other higher-order components, and styled components used as JSX), and
/// gives every function that calls hooks a signature, custom hooks included, so React keeps state
/// when the hooks are unchanged and remounts when they are not. Experimental, behind
/// <c>experimental.fastRefresh</c> in nite.json; <see cref="ReactRefresh"/> is the default.
/// </summary>
/// <remarks>
/// The output is esbuild's code with text inserted, never reprinted, so everything else stays
/// byte for byte as esbuild wrote it; the inline source map is shifted to match. Inserted text
/// never contains a newline, so line numbers do not move.
/// </remarks>
internal static class RefreshTransform
{
    // A Parser holds state while it parses, and modules compile in parallel: one per call.
    private static readonly ParserOptions ParserOptions = new() { EcmaVersion = EcmaVersion.Latest };

    // The hooks React itself provides; any other use* call is a custom hook whose own signature
    // is folded into the caller's.
    private static readonly HashSet<string> BuiltInHooks =
    [
        "useState", "useReducer", "useEffect", "useLayoutEffect", "useMemo", "useCallback", "useRef",
        "useContext", "useImperativeHandle", "useDebugValue", "useId", "useDeferredValue", "useTransition",
        "useInsertionEffect", "useSyncExternalStore", "useFormStatus", "useFormState", "useActionState",
        "useOptimistic",
    ];

    // Readable string literals ("+" stays "+"); the output is a JavaScript module, not HTML.
    private static readonly JsonSerializerOptions Literal = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly HashSet<string> JsxFactories = ["createElement", "jsx", "jsxDEV", "jsxs"];

    /// <summary>
    /// Adds registrations and signatures to a compiled module. Returns null when the code does not
    /// parse (the caller falls back to <see cref="ReactRefresh"/>), and the code unchanged with
    /// <see cref="RefreshInfo.None"/> when there is nothing to register.
    /// </summary>
    /// <param name="code">esbuild's output, with or without an inline source map.</param>
    /// <param name="source">The original source, read for <c>// @refresh reset</c> (esbuild drops comments).</param>
    /// <param name="moduleId">A stable id for the module, the start of every registration id.</param>
    /// <param name="runtimeUrl">The URL of Nite's refresh runtime module.</param>
    public static (string Code, RefreshInfo Info)? Apply(string code, string source, string moduleId, string runtimeUrl)
    {
        Module module;
        try
        {
            module = new Parser(ParserOptions).ParseModule(code);
        }
        catch (Exception ex) when (ex is ParseErrorException or ArgumentException or InvalidOperationException)
        {
            return null;
        }

        var analysis = new Analysis(code, module);
        analysis.Run(forceReset: source.Contains("@refresh reset", StringComparison.Ordinal));
        if (analysis.Registrations.Count == 0 && analysis.Signatures.Count == 0)
        {
            return (code, RefreshInfo.None);
        }

        var edits = analysis.Edits;
        var declarations = analysis.Handles
            .Concat(analysis.Signatures.Select(s => $"{s.Handle} = __nite_refresh.sig()"))
            .ToList();
        if (declarations.Count > 0)
        {
            // At the first statement, after any directives. Imports are hoisted above it, so the
            // runtime is ready, and every handle exists before a component can run.
            var first = module.Body.FirstOrDefault(s => s is not Directive) ?? module.Body.LastOrDefault();
            var at = first?.Start ?? 0;
            edits.Add(new Edit(at, int.MinValue, "var " + string.Join(", ", declarations) + "; "));
        }

        var footer = new StringBuilder();
        footer.Append("import * as __nite_refresh from ").Append(JsonSerializer.Serialize(runtimeUrl, Literal)).Append(";\n");
        foreach (var call in analysis.SignatureCalls)
        {
            footer.Append(call).Append(";\n");
        }
        foreach (var (target, id) in analysis.Registrations)
        {
            footer.Append("__nite_refresh.register(").Append(target).Append(", ")
                .Append(JsonSerializer.Serialize($"{moduleId} {id}", Literal)).Append(");\n");
        }

        var transformed = SourceMapShift.ApplyEdits(code, edits);
        var components = analysis.Registrations.Where(r => !r.Id.Contains('$')).Select(r => new RefreshComponent(r.Id, "")).ToList();
        var info = new RefreshInfo(components, analysis.IsBoundary());
        return (ReactRefresh.Append(transformed, footer.ToString()), info);
    }

    // Babel's test: a capital first letter.
    private static bool IsComponentish(string name) => name.Length > 0 && name[0] is >= 'A' and <= 'Z';

    // esbuild names an anonymous default export "<file>_default".
    private static bool IsAnonymousDefault(string name) => name.EndsWith("_default", StringComparison.Ordinal);

    internal readonly record struct Edit(int Offset, int Order, string Text);

    internal sealed record Signature(string Handle, Node Function);

    private sealed class Analysis(string code, Module module)
    {
        private readonly Dictionary<Node, List<HookCall>> _hookCalls = [];
        private readonly HashSet<string> _bindings = new(StringComparer.Ordinal);
        private readonly HashSet<string> _jsxReferences = new(StringComparer.Ordinal);
        private readonly HashSet<string> _registeredNames = new(StringComparer.Ordinal);
        private bool _forceReset;
        private int _order;

        public List<Edit> Edits { get; } = [];
        public List<string> Handles { get; } = [];
        public List<Signature> Signatures { get; } = [];
        public List<string> SignatureCalls { get; } = [];
        public List<(string Target, string Id)> Registrations { get; } = [];

        public void Run(bool forceReset)
        {
            _forceReset = forceReset;
            CollectBindings();
            Walk(module, null, null);

            foreach (var statement in module.Body.Select(Unwrap))
            {
                switch (statement)
                {
                    case FunctionDeclaration { Id: { } id } when IsComponentish(id.Name):
                        Register(id.Name, id.Name);
                        break;
                    case VariableDeclaration { Declarations.Count: 1 } declaration
                        when declaration.Declarations[0] is { Id: Identifier name, Init: { } init }:
                        RegisterDeclarator(name.Name, init);
                        break;
                }
            }

            foreach (var statement in module.Body.Select(Unwrap))
            {
                SignTopLevel(statement);
            }
        }

        // esbuild normally moves exports into a trailing export { … }; handle inline ones anyway.
        private static Node Unwrap(Statement statement) => statement is ExportNamedDeclaration { Declaration: { } declaration } ? declaration : statement;

        /// <summary>Whether every export is a registered component, so the module can update in place.</summary>
        public bool IsBoundary()
        {
            var exports = new List<string>();
            foreach (var statement in module.Body)
            {
                switch (statement)
                {
                    case ExportAllDeclaration:
                        return false;
                    case ExportNamedDeclaration { Source: not null }:
                        return false;
                    case ExportNamedDeclaration { Declaration: FunctionDeclaration { Id: { } id } }:
                        exports.Add(id.Name);
                        break;
                    case ExportNamedDeclaration { Declaration: VariableDeclaration declaration }:
                        foreach (var declarator in declaration.Declarations)
                        {
                            exports.Add(declarator.Id is Identifier id ? id.Name : "<pattern>");
                        }
                        break;
                    case ExportNamedDeclaration { Declaration: not null }:
                        exports.Add("<declaration>");
                        break;
                    case ExportNamedDeclaration named:
                        exports.AddRange(named.Specifiers.Select(s => s.Local is Identifier local ? local.Name : "<string>"));
                        break;
                    case ExportDefaultDeclaration { Declaration: Identifier id }:
                        exports.Add(id.Name);
                        break;
                    case ExportDefaultDeclaration { Declaration: FunctionDeclaration { Id: { } id } }:
                        exports.Add(id.Name);
                        break;
                    case ExportDefaultDeclaration:
                        exports.Add("<default>");
                        break;
                }
            }
            return exports.Count > 0 && exports.All(_registeredNames.Contains);
        }

        private void Register(string target, string id)
        {
            Registrations.Add((target, id));
            if (target == id)
            {
                _registeredNames.Add(id);
            }
        }

        private string NewHandle()
        {
            var handle = "_c" + (Handles.Count + 1) + "_nite";
            Handles.Add(handle);
            return handle;
        }

        /// <summary>Babel's <c>findInnerComponents</c> for a top-level <c>const Name = init</c>.</summary>
        private void RegisterDeclarator(string name, Expression init)
        {
            var anonymousDefault = IsAnonymousDefault(name) && init is ArrowFunctionExpression or FunctionExpression && ContainsJsx(init);
            if (!IsComponentish(name) && !anonymousDefault)
            {
                return;
            }

            switch (init)
            {
                case ArrowFunctionExpression or FunctionExpression:
                case TaggedTemplateExpression:
                    break;
                case CallExpression { Callee: Identifier { Name: var calleeName } }
                    when calleeName.StartsWith("require", StringComparison.Ordinal) || calleeName.StartsWith("import", StringComparison.Ordinal):
                    return;
                case CallExpression:
                    break;
                default:
                    return;
            }

            if (FindInner(name, init, isDeclaratorInit: true))
            {
                return;
            }
            // Not a function or a wrapped one, but used as an element type (styled.button`…`).
            if (_jsxReferences.Contains(name))
            {
                Register(name, name);
            }
        }

        private bool FindInner(string inferredName, Node node, bool isDeclaratorInit)
        {
            switch (node)
            {
                case Identifier identifier:
                    // memo(Inner): Inner registers itself; the wrapper still counts.
                    return IsComponentish(identifier.Name);
                case ArrowFunctionExpression { Body: ArrowFunctionExpression }:
                    return false;
                case ArrowFunctionExpression or FunctionExpression:
                    RegisterTarget(inferredName, node, isDeclaratorInit);
                    return true;
                case CallExpression { Arguments.Count: > 0 } call when call.Callee is Identifier or MemberExpression:
                    var calleeSource = Source(call.Callee);
                    if (!FindInner(inferredName + "$" + calleeSource, call.Arguments[0], isDeclaratorInit: false))
                    {
                        return false;
                    }
                    RegisterTarget(inferredName, call, isDeclaratorInit);
                    return true;
                default:
                    return false;
            }
        }

        private void RegisterTarget(string id, Node target, bool isDeclaratorInit)
        {
            if (isDeclaratorInit)
            {
                // The declared name holds it: register the binding itself.
                Register(id, id);
                return;
            }
            var handle = NewHandle();
            Edits.Add(new Edit(target.Start, Order(), handle + " = "));
            Register(handle, id);
        }

        /// <summary>Signatures for the functions in a top-level statement, as Babel's exit visitors add them.</summary>
        private void SignTopLevel(Node statement)
        {
            switch (statement)
            {
                case FunctionDeclaration { Id: { } id } function when _hookCalls.ContainsKey(function):
                    var handle = AddSignature(function);
                    SignatureCalls.Add($"{handle}({id.Name}, {SignatureArguments(function)})");
                    break;
                case VariableDeclaration declaration:
                    foreach (var declarator in declaration.Declarations)
                    {
                        if (declarator.Init is null)
                        {
                            continue;
                        }
                        if (declarator is { Id: Identifier name, Init: ArrowFunctionExpression or FunctionExpression } && _hookCalls.ContainsKey(declarator.Init))
                        {
                            var sig = AddSignature(declarator.Init);
                            SignatureCalls.Add($"{sig}({name.Name}, {SignatureArguments(declarator.Init)})");
                        }
                        else
                        {
                            SignInExpression(declarator.Init, []);
                        }
                    }
                    break;
                case ExpressionStatement expression:
                    SignInExpression(expression.Expression, []);
                    break;
            }
        }

        /// <summary>
        /// A function passed through calls (<c>memo(() => …)</c>): wrap it, and each call it is an
        /// argument of, in the signature function, as Babel's <c>findHOCCallPathsAbove</c> does.
        /// </summary>
        private void SignInExpression(Node node, List<CallExpression> callsAbove)
        {
            switch (node)
            {
                case ArrowFunctionExpression or FunctionExpression when _hookCalls.ContainsKey(node):
                    var handle = AddSignature(node);
                    var arguments = SignatureArguments(node);
                    foreach (var target in callsAbove.Prepend<Node>(node))
                    {
                        Edits.Add(new Edit(target.Start, Order(), handle + "("));
                        Edits.Add(new Edit(target.End, EndOrder(), ", " + arguments + ")"));
                    }
                    return;
                case CallExpression call:
                    var withCall = new List<CallExpression>(callsAbove.Count + 1) { call };
                    withCall.AddRange(callsAbove);
                    foreach (var argument in call.Arguments)
                    {
                        SignInExpression(argument, withCall);
                    }
                    return;
                case AssignmentExpression assignment:
                    SignInExpression(assignment.Right, callsAbove);
                    return;
            }
        }

        private string AddSignature(Node function)
        {
            var handle = "_s" + (Signatures.Count + 1) + "_nite";
            Signatures.Add(new Signature(handle, function));
            var body = ((IFunction)function).Body;
            if (body is FunctionBody block)
            {
                Edits.Add(new Edit(block.Start + 1, Order(), handle + "();"));
            }
            else
            {
                // An expression body: make it a block. Insert after "=>" and at the arrow's end, so
                // a parenthesized body (an object literal) keeps its parentheses.
                var arrowAt = code.LastIndexOf("=>", body.Start, body.Start - function.Start, StringComparison.Ordinal);
                Edits.Add(new Edit(arrowAt + 2, Order(), " { " + handle + "(); return"));
                Edits.Add(new Edit(function.End, EndOrder(), "; }"));
            }
            return handle;
        }

        private string SignatureArguments(Node function)
        {
            var calls = _hookCalls[function];
            var key = string.Join('\n', calls.Select(c => c.Name + "{" + c.Key + "}"));
            var forceReset = _forceReset;
            var customHooks = new List<string>();
            foreach (var call in calls.Where(c => !BuiltInHooks.Contains(c.Name)))
            {
                var binding = call.Callee switch
                {
                    Identifier identifier => identifier.Name,
                    MemberExpression { Object: Identifier obj } => obj.Name,
                    _ => null,
                };
                if (binding is not null && _bindings.Contains(binding))
                {
                    customHooks.Add(Source(call.Callee));
                }
                else
                {
                    forceReset = true;
                }
            }

            var hashed = Convert.ToBase64String(SHA1.HashData(Encoding.UTF8.GetBytes(key)));
            var builder = new StringBuilder(JsonSerializer.Serialize(hashed, Literal));
            if (forceReset || customHooks.Count > 0)
            {
                builder.Append(", ").Append(forceReset ? "true" : "false");
            }
            if (customHooks.Count > 0)
            {
                builder.Append(", () => [").Append(string.Join(", ", customHooks)).Append(']');
            }
            return builder.ToString();
        }

        // Text inserted at one offset goes in the order it was added (inner wrappers first at an
        // end, outer first at a start), with every end before every start.
        private int Order() => ++_order;

        private int EndOrder() => ++_order - 1_000_000;

        private string Source(Node node) => code[node.Start..node.End];

        private bool ContainsJsx(Node node)
        {
            var found = false;
            void Visit(Node current)
            {
                if (found)
                {
                    return;
                }
                if (current is CallExpression call && CalleeName(call.Callee) is { } name && JsxFactories.Contains(name))
                {
                    found = true;
                    return;
                }
                foreach (var child in current.ChildNodes)
                {
                    Visit(child);
                }
            }
            Visit(node);
            return found;
        }

        private static string? CalleeName(Node callee) => callee switch
        {
            Identifier identifier => identifier.Name,
            MemberExpression { Computed: false, Property: Identifier property } => property.Name,
            _ => null,
        };

        /// <summary>Names bound at the top level: imports and declarations, which a signature's custom hooks can reference.</summary>
        private void CollectBindings()
        {
            foreach (var statement in module.Body)
            {
                var declaration = statement switch
                {
                    ExportNamedDeclaration { Declaration: { } inner } => inner,
                    ExportDefaultDeclaration { Declaration: Declaration inner } => inner,
                    _ => statement,
                };
                switch (declaration)
                {
                    case ImportDeclaration import:
                        foreach (var specifier in import.Specifiers)
                        {
                            _bindings.Add(specifier.Local.Name);
                        }
                        break;
                    case FunctionDeclaration { Id: { } id }:
                        _bindings.Add(id.Name);
                        break;
                    case ClassDeclaration { Id: { } id }:
                        _bindings.Add(id.Name);
                        break;
                    case VariableDeclaration variables:
                        foreach (var declarator in variables.Declarations)
                        {
                            AddPatternNames(declarator.Id);
                        }
                        break;
                }
            }
        }

        private void AddPatternNames(Node pattern)
        {
            switch (pattern)
            {
                case Identifier identifier:
                    _bindings.Add(identifier.Name);
                    break;
                case ObjectPattern obj:
                    foreach (var property in obj.Properties)
                    {
                        AddPatternNames(property is Property p ? p.Value : property);
                    }
                    break;
                case ArrayPattern array:
                    foreach (var element in array.Elements)
                    {
                        if (element is not null)
                        {
                            AddPatternNames(element);
                        }
                    }
                    break;
                case RestElement rest:
                    AddPatternNames(rest.Argument);
                    break;
                case AssignmentPattern assignment:
                    AddPatternNames(assignment.Left);
                    break;
            }
        }

        /// <summary>Records hook calls by the function they run in, and names used as element types.</summary>
        private void Walk(Node node, Node? parent, Node? function)
        {
            if (node is CallExpression call)
            {
                var name = CalleeName(call.Callee);
                if (name is not null && JsxFactories.Contains(name))
                {
                    foreach (var argument in call.Arguments)
                    {
                        if (argument is Identifier identifier)
                        {
                            _jsxReferences.Add(identifier.Name);
                        }
                    }
                }
                if (name is not null && function is not null && IsHookName(name))
                {
                    var key = parent is VariableDeclarator declarator ? Source(declarator.Id) : "";
                    if (name == "useState" && call.Arguments.Count > 0)
                    {
                        key += "(" + Source(call.Arguments[0]) + ")";
                    }
                    else if (name == "useReducer" && call.Arguments.Count > 1)
                    {
                        key += "(" + Source(call.Arguments[1]) + ")";
                    }
                    if (!_hookCalls.TryGetValue(function, out var calls))
                    {
                        _hookCalls[function] = calls = [];
                    }
                    calls.Add(new HookCall(call.Callee, name, key));
                }
            }

            var inner = node is IFunction ? node : function;
            foreach (var child in node.ChildNodes)
            {
                Walk(child, node, inner);
            }
        }

        // Babel's /^use[A-Z]/.
        private static bool IsHookName(string name) =>
            name.Length > 3 && name.StartsWith("use", StringComparison.Ordinal) && name[3] is >= 'A' and <= 'Z';
    }

    private sealed record HookCall(Node Callee, string Name, string Key);
}
