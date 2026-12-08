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

/** A plain value inside a group of settings. */
type NnzSettingPlain = boolean | number | string | readonly NnzSettingPlain[] | NnzSettingGroup;

/** A group of settings: names with plain values, or with more groups. */
interface NnzSettingGroup {
  readonly [name: string]: NnzSettingPlain;
}

/** A setting made with a field call. T is the value your code reads. */
interface NnzField<T> {
  readonly __nnzField: T;
}

/** What every field call takes as its last input. */
interface NnzFieldOptions {
  /** The name the streamer sees. Left out, it is made from the setting's own name. */
  label?: string;
  /** A short hint behind the info icon. */
  help?: string;
  /** The heading this setting sits under. */
  section?: string;
  /** Shows this setting only while another setting has this value: { mode: 'dark' }. */
  showWhen?: { readonly [name: string]: boolean | number | string };
}

/** The extra choices of a number. */
interface NnzNumberFieldOptions extends NnzFieldOptions {
  /** The lowest number allowed. */
  min?: number;
  /** The highest number allowed. */
  max?: number;
  /** How far one press on the arrows moves the number. */
  step?: number;
}

/**
 * Makes a setting that needs more than a plain value: a label, limits, choices, a color or a picker.
 * Use it inside defineSettings.
 */
declare const field: {
  /** A switch. */
  toggle(value: boolean, options?: NnzFieldOptions): NnzField<boolean>;
  /** A number, with limits if you want. */
  number(value: number, options?: NnzNumberFieldOptions): NnzField<number>;
  /** A text box. */
  text(value: string, options?: NnzFieldOptions): NnzField<string>;
  /** A color picker. */
  color(value: string, options?: NnzFieldOptions): NnzField<string>;
  /** A list of texts the streamer can add to. */
  list(value: readonly string[], options?: NnzFieldOptions): NnzField<string[]>;
  /** A group of settings under one name. */
  group<T extends NnzSettingGroup>(value: T, options?: NnzFieldOptions): NnzField<NnzSettingValue<T>>;
  /** Free JSON: field.json<{ title?: string }>({}). */
  json<T extends NnzJsonValue | object>(value: T, options?: NnzFieldOptions): NnzField<T>;
  /** One choice out of a list of values: field.select('dark', ['dark', 'light']). */
  select<const C extends string>(
    value: NoInfer<C>,
    choices: readonly C[],
    options?: NnzFieldOptions,
  ): NnzField<C>;
  /** Any number of choices out of a list of values. */
  multiselect<const C extends string>(
    value: readonly NoInfer<C>[],
    choices: readonly C[],
    options?: NnzFieldOptions,
  ): NnzField<C[]>;
  /** One choice out of a list: field.select('dark', { dark: 'Dark', light: 'Light' }). */
  select<C extends Record<string, string>>(
    value: NoInfer<keyof C & string>,
    choices: C,
    options?: NnzFieldOptions,
  ): NnzField<keyof C & string>;
  /** Any number of choices out of a list. */
  multiselect<C extends Record<string, string>>(
    value: readonly NoInfer<keyof C & string>[],
    choices: C,
    options?: NnzFieldOptions,
  ): NnzField<(keyof C & string)[]>;
  /** Something the channel has, picked from a list: field.pick('reward'). Empty until the streamer picks one. */
  pick(kind: NnzSettingPicker, options?: NnzFieldOptions): NnzField<string>;
};

/** What defineSettings takes: each setting by name, as a plain value or a field call. */
interface NnzSettingsForm {
  readonly [name: string]:
    | boolean
    | number
    | string
    | readonly string[]
    | NnzSettingGroup
    | NnzField<NnzJsonValue | object>;
}

/** The type of one setting: the kind of its value, not the one value it starts with. */
type NnzSettingValue<V> =
  V extends NnzField<infer T> ? T
  : V extends boolean ? boolean
  : V extends number ? number
  : V extends string ? string
  : V extends readonly [] ? string[]
  : V extends readonly (infer I)[] ? NnzSettingValue<I>[]
  : { -readonly [K in keyof V]: NnzSettingValue<V[K]> };

/** The settings your code reads, typed from the form it declares. */
type NnzDeclaredSettings<F> = { readonly [K in keyof F]: NnzSettingValue<F[K]> };
