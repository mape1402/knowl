# EC-335 catalog action geometry regression

Run `node tests/js/fixtures/ec335-grid-geometry/server.cjs` from the repository root and open `http://127.0.0.1:5277/` in a browser. The fixture loads the repository's catalog JavaScript and CSS; it does not copy their layout logic.

At 1000×400, `measureGeometry().pass` must be true: the row action stays on screen and does not overlap the Create button, which moves into the header. Resize the same tab to 1000×800; `pass` must remain true and the Create button must return to its fixed position. The JSON result is shown at the top of the page and is also available through `window.measureGeometry()`.

At 1000×400, select Cards, scroll the page down 25 px, then call `measureCardGeometry()`. It must report `pass: true`: the Create button stays in the header and never covers the card action. Repeat at 1000×800 after scrolling. The fixture uses the actual catalog CSS and mode-switching JavaScript.
