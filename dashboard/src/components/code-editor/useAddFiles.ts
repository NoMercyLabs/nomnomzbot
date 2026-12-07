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

import { ref, shallowRef, type Ref, type ShallowRef } from 'vue';
import { useI18n } from 'vue-i18n';

import { errorText } from '@/lib/errors';

import { monacoLanguageOf } from './editor-languages';
import { mediaKindOf, mediaPointer } from './media-file';

/** Stores an image or sound with the channel's files and answers its link. */
export type UploadMedia = (file: File) => Promise<string>;

type NewFile = { path: string; file: File };

type AddFilesOptions = {
  has: (path: string) => boolean;
  put: (path: string, text: string) => void;
  // Missing where the project cannot import an image or sound.
  upload: () => UploadMedia | undefined;
  added: (path: string) => void;
};

export type AddFiles = {
  adding: Ref<boolean>;
  /** One line per file that was not added. */
  problems: Ref<readonly string[]>;
  /** The files that wait for a yes because their path is taken. */
  replacing: ShallowRef<readonly NewFile[]>;
  add: (files: readonly NewFile[]) => Promise<void>;
  confirmReplace: () => Promise<void>;
  cancelReplace: () => void;
};

/** Adds files from the computer to the project: code as text, an image or sound as a link to its stored file. */
export function useAddFiles(options: AddFilesOptions) {
  const { t } = useI18n();
  const adding = ref<boolean>(false);
  const problems = ref<readonly string[]>([]);
  const replacing = shallowRef<readonly NewFile[]>([]);

  async function textOf({ path, file }: NewFile): Promise<string> {
    if (mediaKindOf(path) !== null) {
      const upload = options.upload();

      if (!upload)
        throw new Error(t('codeEditor.labels.mediaNotHere'));

      return mediaPointer(await upload(file));
    }

    if (monacoLanguageOf(path) === 'plaintext')
      throw new Error(t('codeEditor.labels.fileKindRefused'));

    return file.text();
  }

  async function write(files: readonly NewFile[]): Promise<void> {
    adding.value = true;

    for (const next of files) {
      try {
        options.put(next.path, await textOf(next));
        options.added(next.path);
      } catch (failure) {
        problems.value = [...problems.value, `${next.file.name}: ${errorText(failure, t)}`];
      }
    }

    adding.value = false;
  }

  async function add(files: readonly NewFile[]): Promise<void> {
    if (adding.value) return;

    problems.value = [];
    replacing.value = files.filter((next) => options.has(next.path));
    await write(files.filter((next) => !replacing.value.includes(next)));
  }

  async function confirmReplace(): Promise<void> {
    const files = replacing.value;

    replacing.value = [];
    await write(files);
  }

  function cancelReplace(): void {
    replacing.value = [];
  }

  return {
    adding,
    problems,
    replacing,
    add,
    confirmReplace,
    cancelReplace,
  } as const satisfies AddFiles;
}
