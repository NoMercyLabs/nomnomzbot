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

// Shows the widget document the parent editor sends in an inner srcdoc frame, which inherits this page's
// editor policy, and passes every other message on: from the editor to the widget, and from the widget to the
// editor. A srcdoc keeps the stack positions the editor maps to the author's lines (about:srcdoc:line:column).
// Only a framing parent is listened to; opened on its own, the page does nothing.
(function () {
    if (window.parent === window) return;

    var widget = document.createElement('iframe');

    widget.setAttribute('sandbox', 'allow-scripts');
    widget.setAttribute('title', 'Widget');
    document.body.append(widget);

    window.addEventListener('message', function (event) {
        var data = event.data;

        if (event.source === window.parent) {
            if (data && typeof data.__nnzDocument === 'string') widget.srcdoc = data.__nnzDocument;
            else if (widget.contentWindow) widget.contentWindow.postMessage(data, '*');

            return;
        }

        if (event.source === widget.contentWindow) window.parent.postMessage(data, '*');
    });

    window.parent.postMessage({ __nnzFrameReady: true }, '*');
})();
