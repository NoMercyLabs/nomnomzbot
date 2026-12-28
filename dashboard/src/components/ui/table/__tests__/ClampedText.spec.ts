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

import { flushPromises, mount } from '@vue/test-utils'
import { defineComponent, h } from 'vue'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { Table, TableBody, TableCell, TableRow } from '..'

const reason = 'The same link was posted by four new accounts within one minute of each other.'

function render() {
  const rowClicked = vi.fn<() => void>()
  const Host = defineComponent(() => () => h(Table, () => h(TableBody, () => h(
    TableRow,
    { onClick: rowClicked },
    () => h(TableCell, { variant: 'text' }, () => reason),
  ))))
  const wrapper = mount(Host, { attachTo: document.body })

  return {
    wrapper,
    rowClicked,
  }
}

// jsdom lays nothing out, so the heights that say "two lines do not hold this text" are given here.
function cutText() {
  vi.spyOn(Element.prototype, 'scrollHeight', 'get').mockReturnValue(80)
  vi.spyOn(Element.prototype, 'clientHeight', 'get').mockReturnValue(40)
}

// The open tooltip places itself by measured sizes, and jsdom has no observer for that.
beforeEach(() => {
  vi.stubGlobal('ResizeObserver', class {
    observe(): void {}
    unobserve(): void {}
    disconnect(): void {}
  })
})

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  document.body.innerHTML = ''
})

describe('TableCell text variant', () => {
  it('limits the width of free text and stops it after two lines', () => {
    const { wrapper } = render()
    const box = wrapper.get('[data-slot=clamped-text]')

    expect(box.classes()).toContain('max-w-xs')
    expect(box.get('[data-clamp]').classes()).toContain('line-clamp-2')
    expect(wrapper.get('[data-slot=table-cell]').classes()).not.toContain('whitespace-nowrap')
  })

  it('shows the whole of a cut text on a tap or Enter, without opening the row', async () => {
    cutText()
    const { wrapper, rowClicked } = render()
    await flushPromises()
    const box = wrapper.get('[data-slot=clamped-text]')

    expect(box.attributes('tabindex')).toBe('0')

    await box.trigger('click')
    await flushPromises()

    const full = document.body.querySelector('[data-slot=tooltip-content]')

    expect(full?.textContent).toContain(reason)
    expect(rowClicked).not.toHaveBeenCalled()
  })

  it('leaves a text that fits as plain text: no tab stop, a click reaches the row', async () => {
    const { wrapper, rowClicked } = render()
    await flushPromises()
    const box = wrapper.get('[data-slot=clamped-text]')

    await box.trigger('click')

    expect(box.attributes('tabindex')).toBeUndefined()
    expect(rowClicked).toHaveBeenCalledOnce()
  })
})
