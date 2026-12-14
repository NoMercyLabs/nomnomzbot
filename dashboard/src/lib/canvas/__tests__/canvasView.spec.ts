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

// The blocks every canvas on the dashboard shares: fitting the canvas in its card, boxes and their CSS, the marks
// drawn over a canvas (handles, snap guides, gap labels), and the pointer gesture that drags or resizes a box.
import { describe, expect, it } from 'vitest';
import { ref } from 'vue';

import { boxOf, boxPx, insetBox, wholeCanvas } from '../box';
import { gapStyle, guideStyle, handleStyle } from '../marks';
import { fitScale } from '../useCanvasView';
import { usePointerGesture, type GestureStep } from '../usePointerGesture';

function pointer(clientX: number, clientY: number, shiftKey = false) {
  const captured: number[] = [];
  const event = {
    clientX,
    clientY,
    shiftKey,
    button: 0,
    pointerId: 7,
    preventDefault: (): undefined => undefined,
    currentTarget: { setPointerCapture: (id: number): void => { captured.push(id); } },
  } as unknown as PointerEvent;

  return { event, captured };
}

describe('fitting a canvas in its card', () => {
  it('scales the canvas to the side that runs out first', () => {
    expect(fitScale({ width: 960, height: 1000 }, { width: 1920, height: 1080 })).toBe(0.5);
    expect(fitScale({ width: 5000, height: 540 }, { width: 1920, height: 1080 })).toBe(0.5);
  });

  it('never shrinks a canvas to nothing while its card has no size yet', () => {
    expect(fitScale({ width: 0, height: 0 }, { width: 1920, height: 1080 })).toBe(0.05);
  });
});

describe('boxes', () => {
  it('takes only the box out of a placement', () => {
    const placed = {
      x: 1,
      y: 2,
      width: 3,
      height: 4,
      rotation: 90,
    };

    expect(boxOf(placed)).toEqual({
      x: 1,
      y: 2,
      width: 3,
      height: 4,
    });
  });

  it('names the whole canvas as a snap target without padding', () => {
    expect(wholeCanvas({ width: 1920, height: 1080 })).toEqual({
      box: {
        x: 0,
        y: 0,
        width: 1920,
        height: 1080,
      },
      padding: {
        top: 0,
        right: 0,
        bottom: 0,
        left: 0,
      },
    });
  });

  it('places a box in canvas pixels', () => {
    expect(boxPx({
      x: 10,
      y: 20,
      width: 30,
      height: 40,
    })).toEqual({
      left: '10px',
      top: '20px',
      width: '30px',
      height: '40px',
    });
  });

  it('takes the padding off a box, never below nothing', () => {
    const padding = {
      top: 5,
      right: 10,
      bottom: 5,
      left: 10,
    };

    expect(insetBox({
      x: 0,
      y: 0,
      width: 100,
      height: 50,
    }, padding)).toEqual({
      x: 10,
      y: 5,
      width: 80,
      height: 40,
    });

    expect(insetBox({
      x: 0,
      y: 0,
      width: 4,
      height: 4,
    }, padding).width).toBe(0);
  });
});

describe('marks over a canvas', () => {
  it('centers a handle on its corner with the pull cursor', () => {
    expect(handleStyle({
      x: 0,
      y: 0,
      width: 100,
      height: 50,
    }, 'se', 10, '1px')).toEqual({
      left: '95px',
      top: '45px',
      width: '10px',
      height: '10px',
      borderWidth: '1px',
      cursor: 'nwse-resize',
    });
  });

  it('draws a vertical guide along its span and a horizontal one across it', () => {
    const base = {
      from: 10,
      to: 60,
      gap: null,
      gapAt: 0,
    };

    expect(guideStyle({
      ...base,
      axis: 'x',
      position: 100,
    }, '1px')).toEqual({
      left: '100px',
      top: '10px',
      height: '50px',
      width: '1px',
    });

    expect(guideStyle({
      ...base,
      axis: 'y',
      position: 100,
    }, '1px')).toEqual({
      top: '100px',
      left: '10px',
      width: '50px',
      height: '1px',
    });
  });

  it('puts a gap label on its guide', () => {
    expect(gapStyle({
      axis: 'x',
      position: 100,
      from: 0,
      to: 10,
      gap: 24,
      gapAt: 40,
    }, '12px')).toEqual({
      left: '100px',
      top: '40px',
      fontSize: '12px',
    });
  });
});

describe('the pointer gesture', () => {
  function track(scale = 0.5) {
    const steps: { state: string; step: GestureStep }[] = [];
    const ends: { state: string; moved: boolean }[] = [];
    const gesture = usePointerGesture<string>(ref(scale), {
      move: (state, step) => steps.push({ state, step }),
      end: (state, moved) => ends.push({ state, moved }),
    });

    return {
      gesture,
      steps,
      ends,
    };
  }

  it('turns screen travel into canvas travel and takes the pointer for the whole drag', () => {
    const { gesture, steps, ends } = track(0.5);
    const press = pointer(100, 100);

    gesture.start(press.event, 'logo');
    gesture.move(pointer(110, 120, true).event);
    gesture.end();

    expect(press.captured).toEqual([7]);
    expect(steps.map(({ state, step }) => [state, step.dx, step.dy, step.shift])).toEqual([['logo', 20, 40, true]]);
    expect(ends).toEqual([{ state: 'logo', moved: true }]);
  });

  it('keeps a press that barely travels a click', () => {
    const { gesture, steps, ends } = track();

    gesture.start(pointer(100, 100).event, 'logo');
    gesture.move(pointer(101, 101).event);
    gesture.end();

    expect(steps).toHaveLength(0);
    expect(ends).toEqual([{ state: 'logo', moved: false }]);
  });

  it('answers that no gesture runs, so a move is a hover', () => {
    const { gesture, ends } = track();

    expect(gesture.move(pointer(5, 5).event)).toBe(false);
    gesture.end();
    expect(ends).toHaveLength(0);
    expect(gesture.running.value).toBe(false);
  });
});
