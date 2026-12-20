'use strict';

/**
 * Escape literal ASCII tildes in generated Markdown so GitHub's GFM renderer
 * does not turn them into strikethrough. Inline code spans and already-escaped
 * tildes are left unchanged.
 */
function escapeLiteralTildes(markdown) {
  let out = '';
  const n = markdown.length;
  let i = 0;
  while (i < n) {
    if (markdown[i] === '`') {
      let runEnd = i;
      while (runEnd < n && markdown[runEnd] === '`') runEnd++;
      const runLen = runEnd - i;
      let closeEnd = -1;
      for (let k = runEnd; k < n && markdown[k] !== '\n'; ) {
        if (markdown[k] === '`') {
          let m = k;
          while (m < n && markdown[m] === '`') m++;
          if (m - k === runLen) { closeEnd = m; break; }
          k = m;
        } else {
          k++;
        }
      }
      if (closeEnd >= 0) {
        out += markdown.slice(i, closeEnd);
        i = closeEnd;
        continue;
      }
      out += markdown.slice(i, runEnd);
      i = runEnd;
      continue;
    }
    if (markdown[i] === '~') {
      let backslashes = 0;
      for (let p = i - 1; p >= 0 && markdown[p] === '\\'; p--) backslashes++;
      if (backslashes % 2 === 0) {
        out += '\\~';
        i++;
        continue;
      }
    }
    out += markdown[i];
    i++;
  }
  return out;
}

module.exports = { escapeLiteralTildes };
