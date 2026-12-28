// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

import {
  computed,
  inject,
  onScopeDispose,
  provide,
  ref,
  shallowReactive,
  useId,
  type ComputedRef,
  type InjectionKey,
  type Ref,
} from 'vue';

// What is wrong with a value: words the form wrote, or a shared message with its numbers.
export type FieldProblem = string | {
  key: string;
  params?: Record<string, string | number>;
};

type FormField = {
  root: Ref<HTMLElement | null>;
  wrong: () => boolean;
  reveal: () => void;
};

type FieldParts = {
  shown: ComputedRef<FieldProblem | undefined>;
  describedBy: ComputedRef<string | undefined>;
  // Each returns what takes the part out again.
  addProblem: (problem: () => FieldProblem | undefined) => () => void;
  addHint: (id: string) => () => void;
};

const formKey: InjectionKey<Set<FormField>> = Symbol('touched-form');
const fieldKey: InjectionKey<FieldParts> = Symbol('touched-field');

const controls = [
  'input:not(:disabled)',
  'textarea:not(:disabled)',
  'button:not(:disabled):not([data-slot="field-info"])',
  '[contenteditable="true"]',
].join(', ');

// The press of a mouse button takes the focus away before the click lands. A message that appears in between moves
// the page, and the click misses its button. So the message waits until the press is over.
let pressed = false;

if (typeof window !== 'undefined') {
  window.addEventListener('mousedown', () => {
    pressed = true;
  }, true);

  window.addEventListener('mouseup', () => {
    pressed = false;
  }, true);
}

function afterPress(run: () => void): void {
  if (!pressed) {
    run();

    return;
  }

  window.addEventListener('mouseup', () => window.setTimeout(run), { once: true });
}

function joinSet<Part>(parts: Set<Part>, part: Part): () => void {
  parts.add(part);

  return () => {
    parts.delete(part);
  };
}

function inPageOrder(first: FormField, second: FormField): number {
  if (first.root.value === null || second.root.value === null)
    return 0;

  const position = first.root.value.compareDocumentPosition(second.root.value);

  return (position & Node.DOCUMENT_POSITION_FOLLOWING) === 0
    ? 1
    : -1;
}

// The form side. Its Save calls check() first: every wrong field then shows its message, the first one gets the
// focus, and false says that nothing may be sent. The right fields count as seen too, so a refusal of the server
// that comes back later shows at once.
export function useTouched() {
  const fields = new Set<FormField>();

  provide(formKey, fields);

  function check(): boolean {
    for (const field of fields) {
      field.reveal();
    }

    const wrong = [...fields]
      .filter((field) => field.wrong())
      .sort(inPageOrder);

    wrong[0]?.root.value?.querySelector<HTMLElement>(controls)?.focus();

    return wrong.length === 0;
  }

  return { check };
}

// The field side: a problem stays quiet until the person leaves the field or presses Save, and goes away as soon
// as the value is right. The controls and the hints inside the field join by themselves.
export function useTouchedField(
  root: Ref<HTMLElement | null>,
  ownProblem: () => FieldProblem | undefined,
  // What the bot refused after the value was sent: it shows at once.
  refusal: () => FieldProblem | undefined = () => undefined,
) {
  const touched = ref<boolean>(false);
  const problems = shallowReactive(new Set<() => FieldProblem | undefined>());
  const hints = shallowReactive(new Set<string>());
  const errorId = useId();

  const problem = computed<FieldProblem | undefined>(() => {
    const own = ownProblem();

    if (own !== undefined && own !== '')
      return own;

    for (const read of problems) {
      const found = read();

      if (found !== undefined)
        return found;
    }

    return undefined;
  });

  const shown = computed<FieldProblem | undefined>(() =>
    (touched.value
      ? problem.value
      : undefined) ?? refusal());

  const describedBy = computed<string | undefined>(() => {
    const ids = [...hints];

    if (shown.value !== undefined) {
      ids.push(errorId);
    }

    return ids.length === 0
      ? undefined
      : ids.join(' ');
  });

  function reveal(): void {
    touched.value = true;
  }

  function leave(event: FocusEvent): void {
    const next = event.relatedTarget;

    // Another part of the same field, or another browser tab: the person is not done here.
    if (next instanceof Node && root.value?.contains(next) === true) return;

    if (next === null && document.activeElement === event.target) return;

    afterPress(reveal);
  }

  provide(fieldKey, {
    shown,
    describedBy,
    addProblem: (read) => joinSet(problems, read),
    addHint: (id) => joinSet(hints, id),
  });

  const form = inject(formKey, null);

  if (form !== null) {
    onScopeDispose(joinSet(form, {
      root,
      wrong: () => problem.value !== undefined,
      reveal,
    }));
  }

  return {
    shown,
    errorId,
    leave,
  };
}

// The control side: what a text box, a number box or a picker says to a screen reader, and the rule it checks
// by itself. Outside a field it says nothing.
export function useFieldControl(problem?: () => FieldProblem | undefined) {
  const field = inject(fieldKey, null);

  if (field !== null && problem !== undefined) {
    onScopeDispose(field.addProblem(problem));
  }

  return {
    invalid: computed<true | undefined>(() =>
      field?.shown.value === undefined
        ? undefined
        : true),
    describedBy: computed<string | undefined>(() => field?.describedBy.value),
  };
}

// The hint side: the text with this id is read out with the control.
export function useFieldHint(id: string): void {
  const field = inject(fieldKey, null);

  if (field !== null) {
    onScopeDispose(field.addHint(id));
  }
}
