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

/**
 * A setting made with a field call. T is the value your code reads.
 * It has no members of its own, so the editor suggests none where you write a setting.
 */
interface NnzField<T> {
  new (): T;
}

/** What every setting can have. */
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

/** The extra choices of a length of time. */
interface NnzDurationFieldOptions extends NnzFieldOptions {
  /** The shortest length allowed, in seconds. */
  min?: number;
  /** The longest length allowed, in seconds. */
  max?: number;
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

/** The choices of a setting: ['dark', 'light'], or { dark: 'Dark', light: 'Light' } with your own words. */
type NnzSettingChoices = readonly string[] | { readonly [value: string]: string };

/** A switch: { default: true }. */
interface NnzToggleSetting extends NnzFieldOptions {
  /** The value it starts with. */
  default: boolean;
}

/** A number: { default: 5, min: 1, max: 10 }. */
interface NnzNumberSetting extends NnzNumberFieldOptions {
  /** The value it starts with. */
  default: number;
  /** A number box, or a length in seconds that the streamer types as minutes and seconds. */
  type?: 'number' | 'duration';
}

/** A number that can be empty: { default: null, type: 'number' }. Your code reads null while it is empty. */
interface NnzEmptyNumberSetting extends NnzNumberFieldOptions {
  /** It starts empty. */
  default: null;
  /** What the streamer fills in. */
  type: 'number';
}

/** A text: { default: 'Hello' }, or a color: { default: '#ff0066', type: 'color' }. */
interface NnzTextSetting extends NnzFieldOptions {
  /** The value it starts with. */
  default: string;
  /** A text box, a color picker, or a field for a time, a date, a moment or a time zone. */
  type?: 'text' | 'color' | 'time' | 'date' | 'datetime' | 'timezone';
}

/** Something the channel has, picked from a list: { default: '', pick: 'reward' }. */
interface NnzPickSetting extends NnzFieldOptions {
  /** Empty until the streamer picks one. */
  default: '';
  /** What the streamer picks from. */
  pick: NnzSettingPicker;
}

/** One choice: { default: 'dark', options: ['dark', 'light'] }. */
interface NnzSelectSetting extends NnzFieldOptions {
  /** The value it starts with. */
  default: string;
  /** The choices. */
  options: NnzSettingChoices;
}

/** A list of texts: { default: [] }. With options, any number of choices. */
interface NnzListSetting extends NnzFieldOptions {
  /** The values it starts with. */
  default: readonly string[];
  /** The choices. */
  options?: NnzSettingChoices;
}

/** A group with a label: { default: { fadeIn: 500 }, label: 'Timing' }. */
interface NnzGroupSetting extends NnzFieldOptions {
  /** The values it starts with. */
  default: NnzSettingGroup;
}

/** A setting written like a Vue prop. */
type NnzSetting =
  | NnzToggleSetting
  | NnzNumberSetting
  | NnzEmptyNumberSetting
  | NnzTextSetting
  | NnzPickSetting
  | NnzSelectSetting
  | NnzListSetting
  | NnzGroupSetting;

/** Makes a setting with limits, choices or a label: field.number(5, { min: 1 }). Use it inside defineSettings. */
declare const field: {
  /** A switch. */
  toggle(value: boolean, options?: NnzFieldOptions): NnzField<boolean>;
  /** A number, with limits if you want. */
  number(value: number, options?: NnzNumberFieldOptions): NnzField<number>;
  /** A number that starts empty: field.number(null). Your code reads null while it is empty. */
  number(value: null, options?: NnzNumberFieldOptions): NnzField<number | null>;
  /** A text box. */
  text(value: string, options?: NnzFieldOptions): NnzField<string>;
  /** A color picker. */
  color(value: string, options?: NnzFieldOptions): NnzField<string>;
  /** A time of the day, as '20:30'. Start with '' for none. */
  time(value: string, options?: NnzFieldOptions): NnzField<string>;
  /** A date, as '2026-12-31'. Start with '' for none. */
  date(value: string, options?: NnzFieldOptions): NnzField<string>;
  /** One moment: a date and a time. Your code reads ISO text, so new Date(settings.start) works. Start with '' for none. */
  dateTime(value: string, options?: NnzFieldOptions): NnzField<string>;
  /** A time zone, as 'Europe/Amsterdam'. Start with '' for none. */
  timeZone(value: string, options?: NnzFieldOptions): NnzField<string>;
  /** A length the streamer types as minutes and seconds. Your code reads seconds: field.duration(90). */
  duration(value: number, options?: NnzDurationFieldOptions): NnzField<number>;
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

/** What defineSettings takes: each setting by name, as a plain value, as { default: ... } or as a field call. */
interface NnzSettingsForm {
  readonly [name: string]:
    | boolean
    | number
    | string
    | readonly string[]
    | NnzSetting
    | (NnzSettingGroup & { readonly default?: never })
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

/** One of the choices. */
type NnzSettingChoice<O> = O extends readonly (infer C)[] ? C : keyof O & string;

/** The type of one setting of the form. */
type NnzFormValue<V> =
  V extends { readonly default: infer D; readonly options: infer O }
    ? D extends readonly string[] ? NnzSettingChoice<O>[] : NnzSettingChoice<O>
  : V extends { readonly default: null } ? number | null
  : V extends { readonly default: infer D } ? NnzSettingValue<D>
  : NnzSettingValue<V>;

/** The settings your code reads, typed from the form it declares. */
type NnzDeclaredSettings<F> = { readonly [K in keyof F]: NnzFormValue<F[K]> };

/** A setting with this default does not have this option. */
interface NnzNoSuchOption {
  /** Nothing fits here, so the option gets a red line. */
  new (option: never): never;
}

/** The default must be one of the options. */
interface NnzNotOneOf<C> {
  /** No text fits here, so the default gets a red line that names the options. */
  new (choice: C): never;
}

/** The options a setting with this default can have. */
type NnzOptionName<V> =
  V extends { readonly default: null } ? keyof NnzEmptyNumberSetting
  : V extends { readonly default: number } ? keyof NnzNumberSetting
  : V extends { readonly default: boolean } ? keyof NnzToggleSetting
  : V extends { readonly default: string; readonly options: NnzSettingChoices } ? keyof NnzSelectSetting
  : V extends { readonly default: string; readonly pick: string } ? keyof NnzPickSetting
  : V extends { readonly default: string } ? keyof NnzTextSetting
  : V extends { readonly default: readonly string[] } ? keyof NnzListSetting
  : keyof NnzGroupSetting;

type NnzCheckedDefault<V> =
  V extends { readonly default: infer D; readonly options: infer O }
    ? D extends NnzSettingChoice<O> | readonly NnzSettingChoice<O>[] ? D : NnzNotOneOf<NnzSettingChoice<O>>
  : V extends { readonly default: infer D } ? D
  : never;

/** Marks a misspelled option, and a default that is not one of the options. */
type NnzCheckedForm<F> = {
  readonly [K in keyof F]: F[K] extends { readonly default: NnzSettingPlain | null }
    ? {
        readonly [P in keyof F[K]]:
          P extends 'default' ? NnzCheckedDefault<F[K]>
          : P extends NnzOptionName<F[K]> ? F[K][P]
          : NnzNoSuchOption;
      }
    : F[K];
};
