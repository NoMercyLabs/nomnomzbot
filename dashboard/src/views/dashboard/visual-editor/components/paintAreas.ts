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

// Where each canvas widget really draws. A full-screen browser source often draws one small thing (a logo in a
// corner), so a click on that thing picks the widget, as a small widget would be picked, and a click on its empty
// rest goes to whatever is under it. Each widget's frame reports the rect around everything it draws.
import { inject, type InjectionKey, provide, shallowReactive } from 'vue';

import type { JsonValue } from '@/lib/json';

import type { Box } from '@/lib/canvas/snap';

/** The rect around what a widget draws, in its own page pixels, and the size of that page. */
export type PaintReport = Box & {
  viewWidth: number;
  viewHeight: number;
};

type Size = Pick<Box, 'width' | 'height'>;

// A box this share of the canvas or more is a full-screen layer; pick.ts uses the same share.
const FULL_CANVAS_SHARE: number = 0.9;

function isFullCanvas(box: Box, canvas: Size): boolean {
  return box.width * box.height >= canvas.width * canvas.height * FULL_CANVAS_SHARE;
}

/** The box a click picks: a full-screen widget's drawn rect on the canvas; every other box as it is. */
export function pickArea(box: Box, report: PaintReport | null, canvas: Size) {
  if (report === null || !isFullCanvas(box, canvas))
    return box;

  const scaleX = box.width / report.viewWidth;
  const scaleY = box.height / report.viewHeight;

  return {
    x: box.x + report.x * scaleX,
    y: box.y + report.y * scaleY,
    width: report.width * scaleX,
    height: report.height * scaleY,
  } as const satisfies Box;
}

const REPORT_FIELDS = ['x', 'y', 'width', 'height', 'viewWidth', 'viewHeight'] as const;

function isReport(value: JsonValue | undefined): value is PaintReport {
  if (typeof value !== 'object' || value === null || Array.isArray(value))
    return false;

  return REPORT_FIELDS.every((field) => typeof value[field] === 'number');
}

/** A frame's paint message: the report, null when it draws nothing, undefined for any other message. */
export function paintReportOf(data: JsonValue): PaintReport | null | undefined {
  if (typeof data !== 'object' || data === null || Array.isArray(data) || !('__nnzPaint' in data))
    return undefined;

  const report = data.__nnzPaint;

  if (report === null)
    return null;

  return isReport(report)
    ? report
    : undefined;
}

// Runs in the widget's page: every half second it measures the text, media and painted boxes on screen and tells
// the editor the rect around them, only when that rect changed.
const REPORTER = `(function(){
var last='';
function seen(el){return !el.checkVisibility||el.checkVisibility({opacityProperty:true,visibilityProperty:true});}
function clear(c){return !c||c==='transparent'||/^rgba\\(.*,\\s*0\\)$/.test(c);}
function paints(s){return !clear(s.backgroundColor)||s.backgroundImage!=='none'||s.boxShadow!=='none'
||(parseFloat(s.borderTopWidth)>0&&!clear(s.borderTopColor));}
function measure(){
var w=innerWidth,h=innerHeight,l=Infinity,t=Infinity,r=-Infinity,b=-Infinity;
function add(q){if(q.width<1||q.height<1||q.right<=0||q.bottom<=0||q.left>=w||q.top>=h)return;
l=Math.min(l,q.left);t=Math.min(t,q.top);r=Math.max(r,q.right);b=Math.max(b,q.bottom);}
var walk=document.createTreeWalker(document.body,NodeFilter.SHOW_ELEMENT|NodeFilter.SHOW_TEXT),n;
while((n=walk.nextNode())){
if(n.nodeType===3){if(!n.textContent.trim()||!n.parentElement||!seen(n.parentElement))continue;
var g=document.createRange();g.selectNodeContents(n);add(g.getBoundingClientRect());continue;}
if(!seen(n))continue;
if(/^(img|svg|canvas|video|iframe)$/i.test(n.tagName)||paints(getComputedStyle(n)))add(n.getBoundingClientRect());}
var report=l===Infinity?null:{x:Math.max(0,l),y:Math.max(0,t),width:Math.min(w,r)-Math.max(0,l),
height:Math.min(h,b)-Math.max(0,t),viewWidth:w,viewHeight:h};
var text=JSON.stringify(report);
if(text!==last){last=text;parent.postMessage({__nnzPaint:report},'*');}}
setInterval(function(){try{measure();}catch(e){}},500);
})();`;

/** The widget page with the paint reporter after it, so the frame says where the widget draws. */
export function withPaintReporter(page: string): string {
  return `${page}<script>${REPORTER}</script>`;
}

export type PaintAreas = {
  set: (widgetId: string, report: PaintReport | null) => void;
  get: (widgetId: string) => PaintReport | null;
  remove: (widgetId: string) => void;
};

const paintAreasKey: InjectionKey<PaintAreas> = Symbol('paintAreas');

export function createPaintAreas() {
  const reports = shallowReactive(new Map<string, PaintReport | null>());

  return {
    set: (widgetId: string, report: PaintReport | null): void => {
      reports.set(widgetId, report);
    },
    get: (widgetId: string): PaintReport | null => reports.get(widgetId) ?? null,
    remove: (widgetId: string): void => {
      reports.delete(widgetId);
    },
  } as const satisfies PaintAreas;
}

export function providePaintAreas(): PaintAreas {
  const areas = createPaintAreas();

  provide(paintAreasKey, areas);

  return areas;
}

/** The editor's paint areas; outside the editor an empty set that nothing reads. */
export function usePaintAreas(): PaintAreas {
  return inject(paintAreasKey, createPaintAreas, true);
}
