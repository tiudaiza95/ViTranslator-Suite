(function (globalScope) {
  'use strict';

  const IGNORED_SELECTOR = [
    '.MessageMeta',
    '.Reactions',
    '.FactCheck',
    '.translation-animation',
    '.text-loading',
    '.time',
    '.replies',
    '.clearfix',
    '.reactions-container',
    '.reactions-renderer',
    '.tgvi-root',
    '.tgvi-toggle-bar',
    '.tgvi-btn-vi',
    '.tgvi-pending-dot',
    '.tgvi-status-badge',
    '.document-container',
    '.document-wrapper',
    '.audio',
    '.poll',
    '.attachment',
    '.reply',
    '.EmbeddedMessage',
    '.WebPage',
    '.webpage',
  ].join(',');

  // Vietnamese-distinctive fallback when TgViLangDetector is unavailable
  const VN_UNIQUE_RE = /[đĐăĂơƠưƯạảấầẩẫậắằẳẵặẹẻẽếềểễệỉịọỏốồổỗộớờởỡợụủứừửữựỳỵỷỹ]/;

  const Detector =
    globalScope.TgViLangDetector ||
    (typeof require === 'function' ? require('./lang_detector.js') : null);

  function isLikelyVietnamese(text) {
    if (!text) return false;
    if (Detector) {
      const det = Detector.detectTextLanguage(text);
      return Boolean(det.isVietnamese && !det.isMixed);
    }
    return VN_UNIQUE_RE.test(text);
  }

  function analyzeForTranslation(text, kind, chatProfile, options) {
    if (Detector) {
      return Detector.shouldSkipForChat(text, kind, chatProfile, options);
    }
    return {
      skip: !text || !text.trim(),
      detection: { lang: 'auto', confidence: 0, isMixed: false, domainHint: 'natural' },
    };
  }

  function shouldSkipTranslation(text, kind, chatProfile, options) {
    return analyzeForTranslation(text, kind, chatProfile, options).skip;
  }

  function isIgnoredElement(el) {
    if (!el || el.nodeType !== 1) return false;
    if (el.matches && el.matches(IGNORED_SELECTOR)) return true;
    return false;
  }

  function collectPlainWithEmojis(node) {
    if (!node) return '';
    if (node.nodeType === 3) return node.nodeValue || '';
    if (node.nodeType !== 1) return '';
    const tag = node.tagName;
    if (tag === 'BR') return '\n';
    if (tag === 'IMG') return node.getAttribute('alt') || '';
    let out = '';
    for (let child = node.firstChild; child; child = child.nextSibling) {
      out += collectPlainWithEmojis(child);
    }
    return out;
  }

  function isRawNonTranslatableLink(linkText, href) {
    const trimmed = linkText.trim();
    if (!trimmed) return true;
    if (/^(\/|@|#)/.test(trimmed)) return true;
    if (/^(https?:\/\/|tg:\/\/|t\.me\/|www\.)/i.test(trimmed)) return true;
    if (!/\p{L}/u.test(trimmed)) return true;
    if (href && trimmed === href.trim()) return true;
    return false;
  }

  function extractTokenizedContent(hostEl, options) {
    const opts = options || {};
    const tokens = [];
    const parts = [];
    const plainParts = [];

    function pushText(str) {
      if (!str) return;
      parts.push(str);
      plainParts.push(str);
    }

    function pushNewline() {
      const joined = parts.join('');
      if (!joined.endsWith('\n\n')) {
        parts.push('\n');
        plainParts.push('\n');
      }
    }

    function walk(node) {
      if (!node) return;
      if (node.nodeType === 3) {
        pushText(node.nodeValue || '');
        return;
      }
      if (node.nodeType !== 1) return;
      if (node !== hostEl && isIgnoredElement(node)) return;

      const tag = node.tagName;

      if (tag === 'BR') {
        parts.push('\n');
        plainParts.push('\n');
        return;
      }

      if (tag === 'IMG') {
        const alt = node.getAttribute('alt') || '';
        pushText(alt);
        return;
      }

      if (tag === 'PRE') {
        const preText = collectPlainWithEmojis(node);
        if (preText.trim()) {
          const idx = tokens.length;
          tokens.push({ type: 'pre', text: preText });
          parts.push(`[[T${idx}]]`);
          plainParts.push(preText);
        }
        return;
      }

      if (tag === 'CODE') {
        const codeText = collectPlainWithEmojis(node);
        if (codeText) {
          const isLongProse = codeText.length > 100 && /\s+/.test(codeText.trim()) && !/[{}();=]/.test(codeText);
          if (isLongProse) {
            pushText(codeText);
          } else {
            const idx = tokens.length;
            tokens.push({ type: 'code', text: codeText });
            parts.push(`[[T${idx}]]`);
            plainParts.push(codeText);
          }
        }
        return;
      }

      if (tag === 'A' || (node.classList && (node.classList.contains('text-entity-link') || node.classList.contains('anchor-url')))) {
        const linkText = collectPlainWithEmojis(node);
        const href = node.getAttribute('href') || '';
        if (linkText) {
          const idx = tokens.length;
          if (opts.noRichLinks || isRawNonTranslatableLink(linkText, href)) {
            tokens.push({ type: 'rawlink', text: linkText, href, origEl: node });
            parts.push(`[[T${idx}]]`);
            plainParts.push(linkText);
          } else {
            tokens.push({ type: 'link', text: linkText, href, origEl: node });
            parts.push(`<e${idx}>${linkText}</e${idx}>`);
            plainParts.push(linkText);
          }
        }
        return;
      }

      const isBlock = tag === 'P' || tag === 'DIV' || tag === 'BLOCKQUOTE' || tag === 'LI' || tag === 'H1' || tag === 'H2' || tag === 'H3';
      if (isBlock && node !== hostEl && parts.length > 0 && !parts[parts.length - 1].endsWith('\n')) {
        pushNewline();
      }

      if (tag === 'LI') {
        pushText('• ');
      }

      for (let child = node.firstChild; child; child = child.nextSibling) {
        walk(child);
      }

      if (isBlock && node !== hostEl && parts.length > 0 && !parts[parts.length - 1].endsWith('\n')) {
        pushNewline();
      }
    }

    walk(hostEl);

    const tokenizedText = parts.join('').replace(/\n{3,}/g, '\n\n').trim();
    const plainSignature = plainParts.join('').replace(/\n{3,}/g, '\n\n').trim();

    return {
      tokenizedText,
      plainSignature,
      tokens,
    };
  }

  function normalizeTranslatedMarkers(str) {
    if (!str) return '';
    return str
      .replace(/\[\[\s*T\s*(\d+)\s*\]\]/gi, '[[T$1]]')
      .replace(/<\s*e\s*(\d+)\s*>([\s\S]*?)<\s*\/\s*e\s*\1\s*>/gi, '<e$1>$2</e$1>');
  }

  function createLinkElement(token, labelText) {
    const a = document.createElement('a');
    a.className = 'tgvi-link';
    a.textContent = labelText || token.text;
    if (token.href && /^(https?:|tg:)/i.test(token.href)) {
      a.href = token.href;
      a.target = '_blank';
      a.rel = 'noopener noreferrer';
    } else {
      a.href = '#';
    }
    a.addEventListener('click', (e) => {
      e.preventDefault();
      e.stopPropagation();
      if (token.origEl && token.origEl.isConnected) {
        token.origEl.click();
        return;
      }
      if (token.href && /^https?:/i.test(token.href)) {
        window.open(token.href, '_blank', 'noopener,noreferrer');
      }
    });
    return a;
  }

  function appendMultilineText(container, text) {
    const lines = text.split('\n');
    for (let i = 0; i < lines.length; i++) {
      if (i > 0) container.appendChild(document.createElement('br'));
      if (lines[i]) container.appendChild(document.createTextNode(lines[i]));
    }
  }

  function buildSafeTranslatedFragment(translatedText, tokens) {
    const fragment = document.createDocumentFragment();
    const safeTokens = Array.isArray(tokens) ? tokens : [];
    const normalized = normalizeTranslatedMarkers(translatedText || '');
    const usedIndices = new Set();

    // Tokenize [[T0]] and <e0>...</e0> safely without innerHTML
    const markerRe = /\[\[T(\d+)\]\]|<e(\d+)>([\s\S]*?)<\/e\2>/g;
    let lastIndex = 0;
    let match;

    while ((match = markerRe.exec(normalized)) !== null) {
      if (match.index > lastIndex) {
        appendMultilineText(fragment, normalized.slice(lastIndex, match.index));
      }

      if (match[1] !== undefined) {
        const idx = Number(match[1]);
        const token = safeTokens[idx];
        if (token) {
          usedIndices.add(idx);
          if (token.type === 'pre') {
            const pre = document.createElement('pre');
            pre.className = 'tgvi-pre';
            pre.textContent = token.text;
            fragment.appendChild(pre);
          } else if (token.type === 'code') {
            const code = document.createElement('code');
            code.className = 'tgvi-code';
            code.textContent = token.text;
            fragment.appendChild(code);
          } else {
            fragment.appendChild(createLinkElement(token, token.text));
          }
        }
      } else if (match[2] !== undefined) {
        const idx = Number(match[2]);
        const innerLabel = match[3];
        const token = safeTokens[idx];
        if (token) {
          usedIndices.add(idx);
          fragment.appendChild(createLinkElement(token, innerLabel || token.text));
        } else {
          appendMultilineText(fragment, innerLabel);
        }
      }

      lastIndex = markerRe.lastIndex;
    }

    if (lastIndex < normalized.length) {
      let tail = normalized.slice(lastIndex);
      // Clean up any dangling half-broken tags if an LLM stripped closing tag
      tail = tail.replace(/<\/?e\d+>/gi, '');
      appendMultilineText(fragment, tail);
    }

    // Recover any critical unconsumed tokens (e.g., if Google fallback dropped a marker)
    for (let i = 0; i < safeTokens.length; i++) {
      if (usedIndices.has(i)) continue;
      const token = safeTokens[i];
      if (!token) continue;
      if (token.type === 'rawlink' || token.type === 'link') {
        // Avoid duplicating if URL/text is already visibly present in normalized output
        if (normalized.includes(token.text)) continue;
        fragment.appendChild(document.createTextNode(' '));
        fragment.appendChild(createLinkElement(token, token.text));
      } else if (token.type === 'code') {
        if (normalized.includes(token.text)) continue;
        fragment.appendChild(document.createTextNode(' '));
        const code = document.createElement('code');
        code.className = 'tgvi-code';
        code.textContent = token.text;
        fragment.appendChild(code);
      } else if (token.type === 'pre') {
        if (normalized.includes(token.text.trim())) continue;
        const pre = document.createElement('pre');
        pre.className = 'tgvi-pre';
        pre.textContent = token.text;
        fragment.appendChild(pre);
      }
    }

    return fragment;
  }

  const api = {
    IGNORED_SELECTOR,
    isLikelyVietnamese,
    analyzeForTranslation,
    shouldSkipTranslation,
    extractTokenizedContent,
    normalizeTranslatedMarkers,
    buildSafeTranslatedFragment,
  };

  if (typeof module !== 'undefined' && module.exports) {
    module.exports = api;
  } else {
    globalScope.TgViTokenizer = api;
  }
})(typeof window !== 'undefined' ? window : globalThis);
