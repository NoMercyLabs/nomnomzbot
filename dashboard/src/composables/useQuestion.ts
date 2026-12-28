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

import { ref, shallowRef } from 'vue';

// One confirm dialog for the rows of a list: `ask` opens it about one row. The subject stays while the dialog
// closes, so its title never goes blank on the way out.
export function useQuestion<Subject>() {
  const subject = shallowRef<Subject | null>(null);
  const asking = ref(false);

  function ask(about: Subject): void {
    subject.value = about;
    asking.value = true;
  }

  return {
    subject,
    asking,
    ask,
  } as const;
}
