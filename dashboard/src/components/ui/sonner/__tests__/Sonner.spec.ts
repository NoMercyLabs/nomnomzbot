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

import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { flushPromises, mount } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import { toast } from 'vue-sonner'
import { i18n } from '@/i18n'
import Toaster from '../Sonner.vue'

const source = readFileSync(resolve(__dirname, '../Sonner.vue'), 'utf8')

describe('Sonner wrapper', () => {
  it('loads the vue-sonner stylesheet, without it every toast renders unstyled and off screen', () => {
    expect(source).toContain("import 'vue-sonner/style.css'")
  })

  it('derives its tint from the oklab popover token, not a wrapped hsl() that never parses', () => {
    expect(source).not.toContain('hsl(var(--popover)')
  })

  it('renders the description in the muted text token, not the light-theme #3f3f3f that vanished on dark', async () => {
    const wrapper = mount(Toaster, { attachTo: document.body, global: { plugins: [i18n] } })
    toast('A new version is ready', { description: 'It loads by itself.', duration: Infinity })
    await flushPromises()

    const description = document.querySelector('[data-description]')
    expect(description?.textContent).toBe('It loads by itself.')
    expect(description?.className).toContain('text-muted-foreground!')

    // The panel below is --popover too: the toast lifts off it, or it melts into the page.
    expect(source).toContain("'--normal-bg': 'color-mix(in oklch, var(--foreground) 6%, var(--popover))'")

    const list = document.querySelector<HTMLElement>('[data-sonner-toaster]')
    expect(list?.style.getPropertyValue('--offset-right')).toBe('48px')
    expect(list?.style.getPropertyValue('--offset-bottom')).toBe('48px')

    toast.dismiss()
    wrapper.unmount()
  })
})
