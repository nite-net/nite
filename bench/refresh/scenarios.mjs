// Edit scenarios for the Fast Refresh bench. Each one writes `files`, lets the page count to 3,
// writes `edit`, and records what happened to the count: kept (3), remounted (0), or the page
// reloaded. Every edit changes the text of #label from "v1" to "v2", so the bench knows the
// update arrived.
//
// `ideal` is what React's own transform (react-refresh/babel, or Oxc's port of it) aims for.
// Scoring compares each engine with the oracle run when there is one, and with `ideal` otherwise.

const counter = (label, extra = "") => `
  const [count, setCount] = useState(0);${extra}
  return (
    <div>
      <button id="inc" onClick={() => setCount((c) => c + 1)}>+</button>
      <span id="count">{count}</span>
      <span id="label">${label}</span>
    </div>
  );`;

export const plain = (label, extra = "") => `import { useState } from "react";

export default function Subject() {${counter(label, extra)}
}
`;

export function scenarios() {
  return [
    {
      name: "function component, text edit",
      ideal: "kept",
      files: { "Subject.tsx": plain("v1") },
      edit: { "Subject.tsx": plain("v2") },
    },
    {
      name: "arrow component, text edit",
      ideal: "kept",
      files: { "Subject.tsx": arrow("v1") },
      edit: { "Subject.tsx": arrow("v2") },
    },
    {
      name: "hook added",
      ideal: "remounted",
      files: { "Subject.tsx": plain("v1") },
      edit: {
        "Subject.tsx": plain("v2", "\n  useEffect(() => {}, []);").replace("{ useState }", "{ useState, useEffect }"),
      },
    },
    {
      name: "hook removed",
      ideal: "remounted",
      files: {
        "Subject.tsx": plain("v1", "\n  useEffect(() => {}, []);").replace("{ useState }", "{ useState, useEffect }"),
      },
      edit: { "Subject.tsx": plain("v2") },
    },
    {
      name: "initial state changed",
      ideal: "remounted",
      files: { "Subject.tsx": plain("v1") },
      edit: { "Subject.tsx": plain("v2").replace("useState(0)", "useState(10)") },
    },
    {
      name: "memo component, text edit",
      ideal: "kept",
      files: { "Subject.tsx": wrapped("memo", "v1") },
      edit: { "Subject.tsx": wrapped("memo", "v2") },
    },
    {
      name: "forwardRef component, text edit",
      ideal: "kept",
      files: { "Subject.tsx": forwardRefSubject("v1") },
      edit: { "Subject.tsx": forwardRefSubject("v2") },
    },
    {
      name: "React.memo through a namespace import",
      ideal: "kept",
      files: { "Subject.tsx": namespaceMemo("v1") },
      edit: { "Subject.tsx": namespaceMemo("v2") },
    },
    {
      name: "custom higher-order component, text edit",
      ideal: "kept",
      files: { "withFrame.tsx": withFrame, "Subject.tsx": hoc("v1") },
      edit: { "Subject.tsx": hoc("v2") },
    },
    {
      name: "two components in one file, edit the second",
      ideal: "kept",
      files: { "Subject.tsx": twoComponents("v1") },
      edit: { "Subject.tsx": twoComponents("v2") },
    },
    {
      name: "anonymous default export, text edit",
      ideal: "kept",
      files: { "Subject.tsx": anonymous("v1") },
      edit: { "Subject.tsx": anonymous("v2") },
    },
    {
      name: "custom hook in the same file changes its hooks",
      ideal: "remounted",
      files: { "Subject.tsx": localHook("v1", "") },
      edit: { "Subject.tsx": localHook("v2", "\n  useRef(null);") },
    },
    {
      name: "custom hook in another module changes its hooks",
      ideal: "remounted",
      files: { "useCounter.ts": hookModule("v1", ""), "Subject.tsx": usesHookModule },
      edit: { "useCounter.ts": hookModule("v2", "\n  useRef(null);") },
    },
    {
      name: "custom hook in another module, text edit",
      ideal: "kept",
      files: { "useCounter.ts": hookModule("v1", ""), "Subject.tsx": usesHookModule },
      edit: { "useCounter.ts": hookModule("v2", "") },
    },
    {
      name: "non-component export changes (propagates to the parent)",
      ideal: "kept",
      files: { "Subject.tsx": withConstant("v1") },
      edit: { "Subject.tsx": withConstant("v2") },
    },
    {
      name: "class component, text edit",
      ideal: "remounted",
      files: { "Subject.tsx": classComponent("v1") },
      edit: { "Subject.tsx": classComponent("v2") },
    },
    {
      name: "@refresh reset comment",
      ideal: "remounted",
      files: { "Subject.tsx": "// @refresh reset\n" + plain("v1") },
      edit: { "Subject.tsx": "// @refresh reset\n" + plain("v2") },
    },
  ];
}

function arrow(label) {
  return `import { useState } from "react";

const Subject = () => {${counter(label)}
};

export default Subject;
`;
}

function wrapped(wrapper, label) {
  return `import { useState, ${wrapper} } from "react";

const Subject = ${wrapper}(function Subject() {${counter(label)}
});

export default Subject;
`;
}

function forwardRefSubject(label) {
  return `import { useState, forwardRef } from "react";

const Subject = forwardRef<HTMLDivElement>((_props, _ref) => {${counter(label)}
});

export default Subject;
`;
}

function namespaceMemo(label) {
  return `import * as React from "react";
import { useState } from "react";

const Subject = React.memo(() => {${counter(label)}
});

export default Subject;
`;
}

const withFrame = `import type { ComponentType } from "react";

export function withFrame<P extends object>(Inner: ComponentType<P>) {
  return function Framed(props: P) {
    return <section><Inner {...props} /></section>;
  };
}
`;

function hoc(label) {
  return `import { useState } from "react";
import { withFrame } from "./withFrame";

const Subject = withFrame(function Inner() {${counter(label)}
});

export default Subject;
`;
}

function twoComponents(label) {
  return `import { useState } from "react";

function Other() {
  const [n, setN] = useState(0);
  return <i id="other" onClick={() => setN(n + 1)}>{n}</i>;
}

export default function Subject() {${counter(label).replace("<div>", "<div>\n      <Other />")}
}
`;
}

function anonymous(label) {
  return `import { useState } from "react";

export default () => {${counter(label)}
};
`;
}

function localHook(label, extra) {
  return `import { useState, useRef } from "react";

function useCounter() {
  const [count, setCount] = useState(0);${extra}
  return [count, setCount] as const;
}

export default function Subject() {
  const [count, setCount] = useCounter();
  return (
    <div>
      <button id="inc" onClick={() => setCount((c) => c + 1)}>+</button>
      <span id="count">{count}</span>
      <span id="label">${label}</span>
    </div>
  );
}
`;
}

function hookModule(label, extra) {
  return `import { useState, useRef } from "react";

export function useCounter() {
  const [count, setCount] = useState(0);${extra}
  return { count, inc: () => setCount((c) => c + 1), label: "${label}" };
}
`;
}

const usesHookModule = `import { useCounter } from "./useCounter";

export default function Subject() {
  const { count, inc, label } = useCounter();
  return (
    <div>
      <button id="inc" onClick={inc}>+</button>
      <span id="count">{count}</span>
      <span id="label">{label}</span>
    </div>
  );
}
`;

function withConstant(label) {
  return `import { useState } from "react";

export const LABEL = "${label}";

export default function Subject() {${counter("{LABEL}")}
}
`;
}

function classComponent(label) {
  return `import { Component } from "react";

export default class Subject extends Component<{}, { count: number }> {
  state = { count: 0 };
  render() {
    return (
      <div>
        <button id="inc" onClick={() => this.setState({ count: this.state.count + 1 })}>+</button>
        <span id="count">{this.state.count}</span>
        <span id="label">${label}</span>
      </div>
    );
  }
}
`;
}
