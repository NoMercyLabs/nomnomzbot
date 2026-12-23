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

// Takes the picture of a recap from inside its preview frame. The frame is sandboxed, so the dashboard cannot read
// its page: a script in that page draws it, and the picture travels back as a message.
import library from 'html-to-image/dist/html-to-image.js?raw';

import { newId } from '@/lib/id';
import type { JsonValue } from '@/lib/json';

import { pngSize, type RecapSize } from './recapExport';

const CAPTURE_TIMEOUT_MS = 30_000;

// Before the picture it waits until the recap shows text, and its fonts, images and entrance animations are done.
// The copy that is drawn has no stylesheet, and the library leaves the parts inside an SVG as they are, so each part
// first gets the look its stylesheet gives it.
// That copy is XML: an HTML comment with two dashes in it would break it, so comments stay out. An image that is gone
// leaves an empty spot instead of no picture at all.
const CAPTURER = `(function(){
var PAINTS=['fill','fill-opacity','stroke','stroke-width','stroke-opacity','stroke-linecap','stroke-linejoin',
'stroke-dasharray','stroke-dashoffset','stop-color','stop-opacity','opacity','display','visibility','transform',
'transform-origin','transform-box','font-family','font-size','font-weight','text-anchor'];
function wait(ms){return new Promise(function(done){setTimeout(done,ms);});}
function atMost(work,ms){return Promise.race([work,wait(ms)]);}
function shown(tries){
if(document.body.innerText.trim())return Promise.resolve();
if(tries<1)return Promise.reject(new Error('The recap drew nothing.'));
return wait(100).then(function(){return shown(tries-1);});}
function images(){return Promise.all(Array.from(document.images,function(img){
return img.complete?null:new Promise(function(done){img.onload=img.onerror=done;});}));}
function animations(){return Promise.all(document.getAnimations().filter(function(a){
return a.effect&&isFinite(a.effect.getComputedTiming().endTime);
}).map(function(a){return a.finished.catch(function(){});}));}
function resolvePaints(){
var parts=Array.from(document.querySelectorAll('svg *'));
var kept=parts.map(function(part){return part.getAttribute('style');});
var drawn=parts.map(function(part){var css=getComputedStyle(part);
return PAINTS.map(function(name){return css.getPropertyValue(name);});});
parts.forEach(function(part,i){PAINTS.forEach(function(name,n){part.style.setProperty(name,drawn[i][n]);});});
return function(){parts.forEach(function(part,i){
if(kept[i]===null)part.removeAttribute('style');else part.setAttribute('style',kept[i]);});};}
function draw(size){
var restore=resolvePaints();
return htmlToImage.toPng(document.body,{width:innerWidth,height:innerHeight,canvasWidth:size.width,
canvasHeight:size.height,pixelRatio:1,cacheBust:true,backgroundColor:'#000',
imagePlaceholder:'data:image/gif;base64,R0lGODlhAQABAAAAACH5BAEKAAEALAAAAAABAAEAAAICTAEAOw==',
onImageErrorHandler:function(){},
filter:function(node){return node.nodeType!==Node.COMMENT_NODE;}}).finally(restore);}
addEventListener('message',function(event){
var ask=event.data&&event.data.__nnzCapture;
if(!ask)return;
function answer(reply){reply.id=ask.id;parent.postMessage({__nnzCaptured:reply},'*');}
shown(50)
.then(function(){return atMost(document.fonts.ready,5000);})
.then(function(){return atMost(images(),5000);})
.then(function(){return atMost(animations(),5000);})
.then(function(){return draw(ask);})
.then(function(url){answer({url:url});},function(error){answer({error:String(error&&error.message||error)});});
});
})();`;

/** The widget page with the capturer after it. */
export function withCapturer(page: string): string {
  const code = `${library}\n${CAPTURER}`.replaceAll('</script', '<\\/script');

  return `${page}<script>${code}</script>`;
}

type Captured = { url: string } | { error: string };

/** The answer to one capture; undefined for every other message of the frame. */
function capturedOf(data: JsonValue, id: string): Captured | undefined {
  if (typeof data !== 'object' || data === null || Array.isArray(data))
    return undefined;

  const reply = data.__nnzCaptured;

  if (typeof reply !== 'object' || reply === null || Array.isArray(reply) || reply.id !== id)
    return undefined;

  return typeof reply.url === 'string'
    ? { url: reply.url }
    : { error: String(reply.error) };
}

function requestPng(target: Window, size: RecapSize): Promise<string> {
  const id = newId();

  return new Promise((resolve, reject) => {
    const listening = new AbortController();
    const timer = setTimeout(() => {
      listening.abort();
      reject(new Error('The recap did not answer with a picture in time.'));
    }, CAPTURE_TIMEOUT_MS);

    window.addEventListener('message', (event: MessageEvent<JsonValue>) => {
      const reply = event.source === target
        ? capturedOf(event.data, id)
        : undefined;

      if (!reply) return;

      clearTimeout(timer);
      listening.abort();

      if ('url' in reply) {
        resolve(reply.url);
      } else {
        reject(new Error(reply.error));
      }
    }, { signal: listening.signal });

    target.postMessage({ __nnzCapture: { id, ...size } }, '*');
  });
}

/** The frame's page as a PNG of exactly `size` pixels. */
export async function captureRecap(target: Window, size: RecapSize): Promise<string> {
  const url = await requestPng(target, size);
  const got = pngSize(url);

  if (got.width !== size.width || got.height !== size.height)
    throw new Error(`The PNG is ${got.width}x${got.height}, not ${size.width}x${size.height}.`);

  return url;
}
