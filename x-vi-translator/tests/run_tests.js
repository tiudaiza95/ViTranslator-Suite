'use strict';

const assert = require('assert');
const fs = require('fs');
const path = require('path');

const ROOT = path.resolve(__dirname, '..');

// ---- 1. Verify manifest.json and referenced files ----
console.log('1. Checking manifest.json and required files...');
const manifestPath = path.join(ROOT, 'manifest.json');
const manifest = JSON.parse(fs.readFileSync(manifestPath, 'utf8'));
assert.strictEqual(manifest.manifest_version, 3);
assert.strictEqual(manifest.version, '3.1.0');
assert.ok(fs.existsSync(path.join(ROOT, manifest.background.service_worker)));
assert.ok(fs.existsSync(path.join(ROOT, manifest.action.default_popup)));
assert.ok(manifest.host_permissions.includes('https://x.com/*'));
assert.ok(manifest.host_permissions.includes('https://twitter.com/*'));
assert.ok(manifest.host_permissions.includes('https://generativelanguage.googleapis.com/*'));
assert.deepStrictEqual(manifest.content_scripts[0].matches, ['https://x.com/*', 'https://twitter.com/*']);
assert.deepStrictEqual(manifest.content_scripts[0].css, ['content.css', 'studio.css']);
assert.deepStrictEqual(manifest.content_scripts[0].js, ['lang_detector.js', 'tokenizer.js', 'studio.js', 'content.js']);
for (const size of ['16', '48', '128']) {
  const iconPath = path.join(ROOT, manifest.icons[size]);
  assert.ok(fs.existsSync(iconPath), `Missing icon ${size}`);
  const buf = fs.readFileSync(iconPath);
  assert.strictEqual(buf.slice(0, 8).toString('hex'), '89504e470d0a1a0a', `Invalid PNG ${size}`);
}
for (const cs of manifest.content_scripts) {
  for (const f of [...(cs.css || []), ...(cs.js || [])]) {
    assert.ok(fs.existsSync(path.join(ROOT, f)), `Missing content script file ${f}`);
  }
}
console.log('   OK');

// ---- 2. Test lang_detector.js ----
console.log('2. Running Smart Language Detector & Bayesian Profiler unit tests...');
const Detector = require(path.join(ROOT, 'lang_detector.js'));

assert.strictEqual(Detector.normalizeLangCode('zh-hans'), 'zh-CN');
assert.strictEqual(Detector.normalizeLangCode('Traditional Chinese'), 'zh-TW');
assert.strictEqual(Detector.normalizeLangCode('jp'), 'ja');
assert.strictEqual(Detector.normalizeLangCode('vn'), 'vi');

// Multi-language detection accuracy (15+ languages)
assert.strictEqual(Detector.detectTextLanguage('Welcome to the official community group! Please verify your wallet.').lang, 'en');
assert.strictEqual(Detector.detectTextLanguage('欢迎加入我们的空投社区，点击下方按钮领取奖励！').lang, 'zh-CN');
assert.strictEqual(Detector.detectTextLanguage('歡迎加入我們的社群，請點擊按鈕領取獎勵並綁定錢包！').lang, 'zh-TW');
assert.strictEqual(Detector.detectTextLanguage('こんにちは！報酬を受け取るには下のボタンを押してください。').lang, 'ja');
assert.strictEqual(Detector.detectTextLanguage('안녕하세요! 보상을 받으려면 아래 버튼을 클릭하세요.').lang, 'ko');
assert.strictEqual(Detector.detectTextLanguage('Привет! Нажмите кнопку ниже, чтобы получить бонус в группе.').lang, 'ru');
assert.strictEqual(Detector.detectTextLanguage('Привіт! Натисніть кнопку нижче, щоб отримати винагороду в Україні.').lang, 'uk');
assert.strictEqual(Detector.detectTextLanguage('Selamat datang di grup resmi kami! Silakan klik tombol untuk klaim hadiah.').lang, 'id');
assert.strictEqual(Detector.detectTextLanguage('¡Hola amigos! Bienvenidos al grupo oficial, hagan clic aquí por favor.').lang, 'es');
assert.strictEqual(Detector.detectTextLanguage('Bonjour à tous ! Bienvenue dans le groupe, cliquez ici pour continuer.').lang, 'fr');
assert.strictEqual(Detector.detectTextLanguage('Hallo zusammen! Willkommen in der Gruppe, bitte klicken Sie hier.').lang, 'de');
assert.strictEqual(Detector.detectTextLanguage('Olá pessoal! Bem-vindos ao grupo, clique aqui para continuar por favor.').lang, 'pt');
assert.strictEqual(Detector.detectTextLanguage('Merhaba arkadaşlar! Grubumuza hoş geldiniz, devam etmek için tıklayın.').lang, 'tr');
assert.strictEqual(Detector.detectTextLanguage('สวัสดีครับ ยินดีต้อนรับเข้าสู่กลุ่มของเรา กรุณากดปุ่มด้านล่าง').lang, 'th');
assert.strictEqual(Detector.detectTextLanguage('مرحباً بكم في مجموعتنا الرسمية، يرجى الضغط على الزر للمتابعة').lang, 'ar');

// Real XChat English slang sentences
const xchatSamples = [
  'nothing much just bored tbh.',
  'im a girl lol',
  'idk u seem fun to talk to ig',
  'what do u do when ur bored',
  'oh so ur a movie person then',
];
const xchatId = 'xchat:4040922312-1349912573592756226';
const profiler = Detector.createChatLanguageProfiler();
for (const msg of xchatSamples) {
  const analysis = Detector.shouldSkipForChat(msg, 'dm', profiler.getProfile(xchatId), { smartPerChatSkipVi: true });
  assert.strictEqual(analysis.skip, false, `Should not skip XChat English slang: ${msg}`);
  assert.strictEqual(analysis.detection.lang, 'en', `Should detect English for: ${msg}`);
  assert.strictEqual(analysis.detection.isVietnamese, false);
  profiler.observe(xchatId, msg, analysis.detection);
}
assert.strictEqual(profiler.getProfile(xchatId).dominantLang, 'en');
assert.strictEqual(profiler.resolveOutgoingLang(xchatId).code, 'en');

// Accented & unaccented Vietnamese vs non-false-positive foreign sentences
assert.strictEqual(Detector.detectTextLanguage('Xin chào mọi người, hôm nay thế nào?').isVietnamese, true);
assert.strictEqual(Detector.detectTextLanguage('chao ban, minh muon hoi ve cai nay duoc khong').isVietnamese, true);
assert.strictEqual(Detector.detectTextLanguage('Welcome to Việt Nam! Please register to claim bonus.').isVietnamese, false);

// Mixed / code-switched detection
const mixedDet = Detector.detectTextLanguage('兄弟们 check this new airdrop claim link now!');
assert.strictEqual(mixedDet.isMixed, true);
assert.ok(mixedDet.languages.includes('zh-CN'));
assert.ok(mixedDet.languages.includes('en'));

// Domain detection
assert.strictEqual(Detector.detectDomainHint('Claim your token airdrop before snapshot ends!').domain, 'tech_crypto');
assert.strictEqual(Detector.detectDomainHint('Official announcement: scheduled maintenance notice.').domain, 'formal');

// Bayesian per-chat profiler: JA vs ZH Kanji disambiguation & VN chat loanword skip
const jaChat = 'xchat:ja_user';
const zhChat = 'xchat:zh_user';
const vnChat = 'xchat:vn_user';
profiler.observe(jaChat, 'これは日本語のテストチャットです。よろしくお願いします！');
profiler.observe(jaChat, '下のボタンをクリックして報酬を受け取ってください。');
profiler.observe(zhChat, '欢迎来到中文交流群，大家一起讨论空投项目！');
profiler.observe(zhChat, '请先绑定钱包再点击领取奖励按钮。');
profiler.observe(vnChat, 'Chào bạn, hôm nay có kèo nào mới không?');
profiler.observe(vnChat, 'Mọi người kiểm tra lại ví giúp mình nhé.');

assert.strictEqual(Detector.detectTextLanguage('了解', { chatProfile: profiler.getProfile(jaChat) }).lang, 'ja');
assert.strictEqual(Detector.detectTextLanguage('了解', { chatProfile: profiler.getProfile(zhChat) }).lang, 'zh-CN');
assert.strictEqual(Detector.shouldSkipForChat('ok check', 'dm', profiler.getProfile(vnChat)).skip, true);
assert.strictEqual(Detector.shouldSkipForChat('ok', 'dm', profiler.getProfile(xchatId)).skip, false);
assert.strictEqual(profiler.resolveOutgoingLang(zhChat).code, 'zh-CN');
assert.strictEqual(profiler.resolveOutgoingLang(jaChat).code, 'ja');

// Per-chat pronoun mode persistence
assert.strictEqual(profiler.getPronounMode(xchatId), 'auto');
profiler.setPronounMode(xchatId, 'anh_em');
assert.strictEqual(profiler.getPronounMode(xchatId), 'anh_em');
assert.strictEqual(profiler.getProfile(xchatId).pronounMode, 'anh_em');
const exportedProfiles = profiler.exportState(50);
const restoredProfiler = Detector.createChatLanguageProfiler(exportedProfiles);
assert.strictEqual(restoredProfiler.getPronounMode(xchatId), 'anh_em');
console.log('   OK');

// ---- 3. Minimal DOM shim for testing tokenizer.js on XChat & X Tweets ----
class MockClassList {
  constructor(el) {
    this.el = el;
    this._set = new Set();
  }
  add(...names) {
    names.forEach((n) => n && this._set.add(n));
  }
  remove(...names) {
    names.forEach((n) => this._set.delete(n));
  }
  contains(name) {
    return this._set.has(name);
  }
  get value() {
    return Array.from(this._set).join(' ');
  }
}

class MockNode {
  constructor(nodeType, nodeValue = '') {
    this.nodeType = nodeType;
    this.nodeValue = nodeValue;
    this.parentNode = null;
    this.childNodes = [];
  }
  get firstChild() {
    return this.childNodes[0] || null;
  }
  get nextSibling() {
    if (!this.parentNode) return null;
    const idx = this.parentNode.childNodes.indexOf(this);
    return idx >= 0 ? this.parentNode.childNodes[idx + 1] || null : null;
  }
}

class MockElement extends MockNode {
  constructor(tagName, attrs = {}) {
    super(1);
    this.tagName = tagName.toUpperCase();
    this.attrs = { ...attrs };
    this.classList = new MockClassList(this);
    if (attrs.class) {
      attrs.class.split(/\s+/).forEach((c) => this.classList.add(c));
    }
    this.listeners = {};
    this.isConnected = true;
    this.clickedCount = 0;
  }
  getAttribute(name) {
    if (name === 'class') return this.classList.value;
    return this.attrs[name] ?? null;
  }
  setAttribute(name, val) {
    this.attrs[name] = String(val);
    if (name === 'class') {
      this.classList = new MockClassList(this);
      String(val).split(/\s+/).forEach((c) => this.classList.add(c));
    }
  }
  set className(val) {
    this.setAttribute('class', val);
  }
  get className() {
    return this.classList.value;
  }
  set textContent(val) {
    this.childNodes = [];
    if (val !== undefined && val !== null && String(val) !== '') {
      this.appendChild(new MockNode(3, String(val)));
    }
  }
  get textContent() {
    return this.childNodes
      .map((c) => (c.nodeType === 3 ? c.nodeValue : c.textContent))
      .join('');
  }
  appendChild(child) {
    if (child.nodeType === 11) {
      const items = [...child.childNodes];
      items.forEach((c) => this.appendChild(c));
      return child;
    }
    child.parentNode = this;
    this.childNodes.push(child);
    return child;
  }
  addEventListener(type, fn) {
    (this.listeners[type] = this.listeners[type] || []).push(fn);
  }
  click() {
    this.clickedCount++;
    const fns = this.listeners.click || [];
    const evt = { preventDefault() {}, stopPropagation() {} };
    fns.forEach((fn) => fn(evt));
  }
  matches(selector) {
    const parts = selector.split(',').map((s) => s.trim());
    return parts.some((sel) => {
      if (sel.startsWith('.')) return this.classList.contains(sel.slice(1));
      const attrMatch = sel.match(/^\[data-testid="([^"]+)"\]$/);
      if (attrMatch) return this.attrs['data-testid'] === attrMatch[1];
      return this.tagName === sel.toUpperCase();
    });
  }
}

class MockDocumentFragment extends MockNode {
  constructor() {
    super(11);
  }
  appendChild(child) {
    child.parentNode = this;
    this.childNodes.push(child);
    return child;
  }
  get textContent() {
    return this.childNodes
      .map((c) => (c.nodeType === 3 ? c.nodeValue : c.textContent))
      .join('');
  }
}

global.document = {
  createElement: (tag) => new MockElement(tag),
  createTextNode: (txt) => new MockNode(3, String(txt)),
  createDocumentFragment: () => new MockDocumentFragment(),
};
global.window = {
  openCalls: [],
  open(url) {
    this.openCalls.push(url);
  },
};

const Tokenizer = require(path.join(ROOT, 'tokenizer.js'));

console.log('3. Running XChat & X Tweet Tokenizer unit tests...');
assert.strictEqual(Tokenizer.shouldSkipTranslation('https://x.com/elsie6zbm', 'tweet'), true);
assert.strictEqual(Tokenizer.shouldSkipTranslation('@elsie6zbm', 'dm'), true);
assert.strictEqual(Tokenizer.shouldSkipTranslation('nothing much just bored tbh.', 'dm'), false);
assert.strictEqual(Tokenizer.shouldSkipTranslation('Xin chào bạn nhé', 'dm'), true);

// Test XChat span[data-message-text] structure
const xchatMsgSpan = new MockElement('span', { 'data-message-text': '' });
const xchatDirSpan = new MockElement('span', { dir: 'auto' });
const xchatInnerSpan = new MockElement('span');
xchatInnerSpan.textContent = 'aww thats sweet';
xchatDirSpan.appendChild(xchatInnerSpan);
xchatMsgSpan.appendChild(xchatDirSpan);

const xchatExtracted = Tokenizer.extractTokenizedContent(xchatMsgSpan);
assert.strictEqual(xchatExtracted.tokenizedText, 'aww thats sweet');
assert.strictEqual(xchatExtracted.plainSignature, 'aww thats sweet');

// Test X Tweet with Twemoji, @mention, #hashtag, $BTC cashtag, URL, <code>, and ignored element
const tweetHost = new MockElement('div', { 'data-testid': 'tweetText' });
const emojiFire = new MockElement('img', { alt: '🔥' });
const mentionLink = new MockElement('a', { href: '/elonmusk' });
mentionLink.textContent = '@elonmusk';
const hashLink = new MockElement('a', { href: '/hashtag/AI' });
hashLink.textContent = '#AI';
const cashtagLink = new MockElement('a', { href: '/search?q=%24BTC' });
cashtagLink.textContent = '$BTC';
const articleLink = new MockElement('a', { href: 'https://t.co/abc123' });
articleLink.textContent = 'Read full thread';
const codeEl = new MockElement('code');
codeEl.textContent = 'npm run build';
const preEl = new MockElement('pre');
preEl.textContent = 'const x = 1;';
const statusSlot = new MockElement('div', { 'data-testid': 'message-status-slot' });
statusSlot.textContent = 'Đã xem';

tweetHost.appendChild(emojiFire);
tweetHost.appendChild(new MockNode(3, ' Hey '));
tweetHost.appendChild(mentionLink);
tweetHost.appendChild(new MockNode(3, ' check '));
tweetHost.appendChild(hashLink);
tweetHost.appendChild(new MockNode(3, ' and '));
tweetHost.appendChild(cashtagLink);
tweetHost.appendChild(new MockNode(3, ' or '));
tweetHost.appendChild(articleLink);
tweetHost.appendChild(new MockElement('br'));
tweetHost.appendChild(codeEl);
tweetHost.appendChild(new MockElement('br'));
tweetHost.appendChild(preEl);
tweetHost.appendChild(statusSlot);

const tweetExtracted = Tokenizer.extractTokenizedContent(tweetHost);
assert.ok(!tweetExtracted.tokenizedText.includes('Đã xem'), 'Must ignore message-status-slot');
assert.strictEqual(
  tweetExtracted.tokenizedText,
  '🔥 Hey [[T0]] check [[T1]] and [[T2]] or <e3>Read full thread</e3>\n[[T4]]\n[[T5]]'
);
assert.strictEqual(tweetExtracted.tokens.length, 6);

const frag = Tokenizer.buildSafeTranslatedFragment(
  '🔥 Này [[ T0 ]] xem [[T1]] và [[T2]] hoặc <e3>Đọc toàn bộ chuỗi</e3>\n[[T4]]\n[[T5]]',
  tweetExtracted.tokens
);
const outBox = new MockElement('div');
outBox.appendChild(frag);
assert.ok(outBox.textContent.includes('@elonmusk'));
assert.ok(outBox.textContent.includes('#AI'));
assert.ok(outBox.textContent.includes('$BTC'));
assert.ok(outBox.textContent.includes('Đọc toàn bộ chuỗi'));
assert.ok(outBox.textContent.includes('npm run build'));
assert.ok(outBox.textContent.includes('const x = 1;'));
const renderedLinks = outBox.childNodes.filter((n) => n.nodeType === 1 && n.tagName === 'A');
assert.strictEqual(renderedLinks.length, 4);
renderedLinks[3].click();
assert.strictEqual(articleLink.clickedCount, 1);
console.log('   OK');

// ---- 4. Test background.js ----
console.log('4. Running Background API & Context-Aware Cache unit tests...');
const storageMem = {};
global.chrome = {
  storage: {
    local: {
      async get(key) {
        return { [key]: storageMem[key] };
      },
      async set(obj) {
        Object.assign(storageMem, obj);
      },
      async remove(key) {
        delete storageMem[key];
      },
    },
  },
};

const fetchCalls = [];
let mockFetchMode = 'groq_ok';
global.fetch = async (url, opts) => {
  fetchCalls.push({ url, opts });
  if (url.includes('/openai/v1/models')) {
    return {
      ok: true,
      status: 200,
      async json() {
        return {
          data: [
            { id: 'qwen/qwen3.8-27b' },
            { id: 'whisper-large-v3' },
            { id: 'openai/gpt-oss-120b' },
          ],
        };
      },
    };
  }
  if (url.includes('api.groq.com')) {
    const bodyObj = JSON.parse(opts.body);
    if (mockFetchMode === 'groq_429' || mockFetchMode === 'all_429') {
      return {
        ok: false,
        status: 429,
        headers: { get: () => '10' },
        async text() {
          return 'Rate limit reached. Please try again in 14m24s.';
        },
      };
    }
    if (mockFetchMode === 'key1_429' && opts?.headers?.Authorization === 'Bearer gsk_key_1') {
      return {
        ok: false,
        status: 429,
        headers: { get: () => '0' },
        async text() {
          return 'Rate limit reached. Please try again in 14m24s.';
        },
      };
    }
    if (mockFetchMode === 'qwen_429_failover' && bodyObj.model === 'qwen/qwen3.8-27b') {
      return {
        ok: false,
        status: 429,
        headers: { get: () => '10' },
        async text() {
          return 'qwen rate limit';
        },
      };
    }
    const sysMsg = bodyObj.messages[0].content;
    if (sysMsg.includes('REFINE TASK')) {
      return {
        ok: true,
        status: 200,
        async json() {
          return {
            choices: [
              {
                message: {
                  content: JSON.stringify({
                    best: 'Comedies, dramas, Marvel. U?',
                    alt: 'Mostly comedies & Marvel, u?',
                    backVi: 'Hài, tâm lý, Marvel. Còn bạn?',
                    altBackVi: 'Chủ yếu hài và Marvel, bạn thì sao?',
                    note: 'Đã rút gọn tự nhiên hơn.',
                    warning: '',
                  }),
                },
              },
            ],
          };
        },
      };
    }
    if (sysMsg.includes('translate Vietnamese messages')) {
      return {
        ok: true,
        status: 200,
        async json() {
          return {
            choices: [
              {
                message: {
                  content: JSON.stringify({
                    best: 'Yeah, I really enjoy sci-fi movies!',
                    alt: 'Totally, love sci-fi!',
                    backVi: 'Ừ, mình rất thích phim khoa học viễn tưởng!',
                    altBackVi: 'Chuẩn luôn, mê phim viễn tưởng!',
                    note: 'Đã chỉnh theo văn phong thân mật.',
                    warning: '',
                  }),
                },
              },
            ],
          };
        },
      };
    }
    if (sysMsg.includes('generate exactly 3 distinct')) {
      return {
        ok: true,
        status: 200,
        async json() {
          return {
            choices: [
              {
                message: {
                  content: JSON.stringify({
                    suggestions: [
                      { label: '😊 Thân mật', vi: 'Mình thích xem phim hài với Marvel nè', foreign: 'Mostly comedies and Marvel movies haha' },
                      { label: '❓ Hỏi lại', vi: 'Còn bạn thì hay xem thể loại gì?', foreign: 'Mostly comedies and Marvel, what about you?' },
                      { label: '😄 Hài hước', vi: 'Phim hài với siêu anh hùng để đỡ chán haha', foreign: 'Comedies and superhero stuff to cure the boredom lol' },
                    ],
                  }),
                },
              },
            ],
          };
        },
      };
    }
    if (sysMsg.includes('slang')) {
      return {
        ok: true,
        status: 200,
        async json() {
          return {
            choices: [
              {
                message: {
                  content: JSON.stringify({
                    summary: 'Người này đang tỏ ra thoải mái, thấy bạn nói chuyện vui và gợi mở.',
                    slang: [
                      { term: 'idk', meaning: 'I don’t know (tớ không biết nữa)' },
                      { term: 'ig', meaning: 'I guess (chắc vậy / đoán thế)' },
                    ],
                    tip: 'Bạn có thể đùa nhẹ lại hoặc hỏi thêm sở thích của họ.',
                  }),
                },
              },
            ],
          };
        },
      };
    }
    return {
      ok: true,
      status: 200,
      async json() {
        return {
          choices: [
            {
              message: {
                content: JSON.stringify({
                  translations: [
                    { id: 1, lang: 'en', vi: 'Không có gì nhiều, thật ra chỉ hơi chán thôi.' },
                    { id: 2, lang: 'en', vi: 'Tớ là con gái haha' },
                  ],
                }),
              },
            },
          ],
        };
      },
    };
  }
  if (url.includes('generativelanguage.googleapis.com')) {
    if (url.includes('/models?key=')) {
      return {
        ok: true,
        status: 200,
        async json() {
          return {
            models: [
              { name: 'models/gemini-flash-lite-latest', supportedGenerationMethods: ['generateContent'] },
              { name: 'models/gemini-3.5-flash-lite', supportedGenerationMethods: ['generateContent'] },
              { name: 'models/gemini-3-flash-preview', supportedGenerationMethods: ['generateContent'] },
            ],
          };
        },
      };
    }
    if (mockFetchMode === 'all_429') {
      return {
        ok: false,
        status: 429,
        headers: { get: () => '30' },
        async text() {
          return 'Quota exceeded. Please try again in 30s.';
        },
      };
    }
    const bodyObj = JSON.parse(opts.body);
    const sysText = bodyObj.systemInstruction?.parts?.[0]?.text || '';
    const isOutgoing = sysText.includes('translate Vietnamese messages');
    const jsonPayload = isOutgoing
      ? {
          best: 'Hey, love sci-fi! (Gemini)',
          alt: 'Same, sci-fi rocks! (Gemini)',
          backVi: 'Chào, mình mê phim viễn tưởng! (Gemini)',
          altBackVi: 'Chuẩn, phim viễn tưởng đỉnh!',
          note: '',
          warning: '',
        }
      : {
          translations: [
            { id: 1, lang: 'en', vi: 'Tin dịch bằng Gemini AI' },
            { id: 5, lang: 'en', vi: 'Tin dịch bằng Gemini AI' },
          ],
        };
    return {
      ok: true,
      status: 200,
      async json() {
        return {
          candidates: [
            {
              content: {
                parts: [{ text: JSON.stringify(jsonPayload) }],
              },
            },
          ],
        };
      },
    };
  }
  if (url.includes('translate.googleapis.com')) {
    const isReverseToVi = url.includes('tl=vi') && url.includes('sl=en') && url.includes('Ch%C3%A0o');
    return {
      ok: true,
      status: 200,
      async json() {
        return isReverseToVi
          ? [[['Xin chào (Google ngược)', 'Hello', null, null, 1]], null, 'en']
          : [[['Chào bạn (Google)', 'Hello', null, null, 1]], null, 'en'];
      },
    };
  }
  throw new Error('Unexpected fetch url: ' + url);
};

const Bg = require(path.join(ROOT, 'background.js'));

(async () => {
  const defSettings = await Bg.getSettings();
  assert.strictEqual(defSettings.groqModel, 'qwen/qwen3.8-27b');
  assert.strictEqual(defSettings.translateDMs, true);
  assert.strictEqual(defSettings.translateTweets, true);
  assert.strictEqual(defSettings.tone, 'auto');
  assert.strictEqual(defSettings.outgoingTargetLang, 'auto');
  assert.strictEqual(defSettings.groqApiKey, '');

  const promptNatural = Bg.buildGroqSystemPrompt(
    'auto',
    { chatTitle: 'Elsie⭐', dominantLang: 'en', pronounMode: 'anh_em' },
    { customGlossary: 'mavel = Marvel\nphim tâm lý -> drama movies' }
  );
  assert.ok(promptNatural.includes('X (Twitter)'));
  assert.ok(promptNatural.includes('Elsie⭐'));
  assert.ok(promptNatural.includes('"em"'));
  assert.ok(promptNatural.includes('"anh"'));
  assert.ok(promptNatural.includes('mavel'));

  // Reasoning effort & glossary parser
  assert.strictEqual(Bg.resolveReasoningEffort('qwen/qwen3.8-27b'), 'none');
  assert.strictEqual(Bg.resolveReasoningEffort('openai/gpt-oss-120b'), 'low');
  assert.strictEqual(Bg.resolveReasoningEffort('openai/gpt-oss-20b'), 'low');
  assert.strictEqual(Bg.parseCustomGlossary('mavel = Marvel\nphim tâm lý -> drama movies').pairs.length, 2);
  assert.deepStrictEqual(Bg.getGroqFailoverChain('qwen/qwen3.8-27b'), ['qwen/qwen3.8-27b', 'openai/gpt-oss-120b', 'openai/gpt-oss-20b']);

  const parsedThink = Bg.parseGroqBatchJson('<think>ok</think>```json\n{"translations":[{"id":0,"lang":"en","vi":"Chán quá"}]}\n```');
  assert.strictEqual(parsedThink.get(0).vi, 'Chán quá');
  assert.strictEqual(parsedThink.get(0).lang, 'en');

  // Batch translation via Groq with role + pronounMode + glossary + reasoning_effort
  await Bg.saveSettings({ groqApiKey: 'gsk_test_123', customGlossary: 'tbh = thật lòng' });
  const prevCount = fetchCalls.length;
  const res = await Bg.handleTranslateBatch({
    chatContext: { chatId: xchatId, chatTitle: 'Elsie⭐', dominantLang: 'en', domainHint: 'natural', pronounMode: 'anh_em' },
    contextSnippets: [{ role: 'them', text: 'What do you need?' }],
    items: [
      { id: 1, kind: 'dm', role: 'them', text: 'nothing much just bored tbh.', detectedLang: 'en', confidence: 0.98 },
      { id: 2, kind: 'dm', role: 'me', text: 'im a girl lol', detectedLang: 'en', confidence: 0.82 },
    ],
  });
  assert.strictEqual(res.ok, true);
  assert.strictEqual(res.results[1].vi, 'Không có gì nhiều, thật ra chỉ hơi chán thôi.');
  assert.strictEqual(res.results[2].vi, 'Tớ là con gái haha');
  assert.strictEqual(fetchCalls.length, prevCount + 1);
  const lastInBody = JSON.parse(fetchCalls[fetchCalls.length - 1].opts.body);
  assert.strictEqual(lastInBody.reasoning_effort, 'none');
  assert.ok(lastInBody.messages[0].content.includes('tbh'));
  assert.ok(lastInBody.messages[1].content.includes('"role":"them"'));
  assert.ok(lastInBody.messages[1].content.includes('"pronounMode":"anh_em"'));

  // Cache hit for same pronounMode, cache miss when pronounMode changes
  const cachedRes = await Bg.handleTranslateBatch({
    chatContext: { chatId: xchatId, chatTitle: 'Elsie⭐', dominantLang: 'en', domainHint: 'natural', pronounMode: 'anh_em' },
    items: [{ id: 9, kind: 'dm', text: 'im a girl lol', detectedLang: 'en' }],
  });
  assert.strictEqual(cachedRes.results[9].cached, true);
  assert.strictEqual(fetchCalls.length, prevCount + 1);

  const diffPronounRes = await Bg.handleTranslateBatch({
    chatContext: { chatId: xchatId, chatTitle: 'Elsie⭐', dominantLang: 'en', domainHint: 'natural', pronounMode: 'minh_ban' },
    items: [{ id: 2, kind: 'dm', text: 'im a girl lol', detectedLang: 'en' }],
  });
  assert.strictEqual(diffPronounRes.results[2].cached, false);
  assert.strictEqual(diffPronounRes.results[2].engine, 'groq');
  assert.strictEqual(fetchCalls.length, prevCount + 2);
  await Bg.saveSettings({ customGlossary: '' });

  // Studio shouldAutoTranslateComposerText tests
  const Studio = require(path.join(ROOT, 'studio.js'));
  assert.strictEqual(Studio.shouldAutoTranslateComposerText('Hài, tâm lý, mavel', 'en', '', Detector), true);
  assert.strictEqual(Studio.shouldAutoTranslateComposerText('chao ban, ban dang lam gi the', 'en', '', Detector), true);
  assert.strictEqual(Studio.shouldAutoTranslateComposerText('mostly comedies and marvel movies', 'en', '', Detector), false);
  assert.strictEqual(Studio.shouldAutoTranslateComposerText('/start', 'en', '', Detector), false);
  assert.strictEqual(Studio.shouldAutoTranslateComposerText('https://x.com/home', 'en', '', Detector), false);
  assert.strictEqual(Studio.shouldAutoTranslateComposerText('Yeah, I really enjoy sci-fi movies!', 'en', 'Yeah, I really enjoy sci-fi movies!', Detector), false);
  assert.strictEqual(Studio.shouldAutoTranslateComposerText('Xin chào', 'vi', '', Detector), false);

  // Rich Outgoing translation with Chameleon mirroring & dual backVi
  const outRes = await Bg.handleTranslateOutgoing({
    text: 'Ừ, mình rất thích xem phim khoa học viễn tưởng!',
    targetLang: 'auto',
    vibe: 'friendly',
    recentMessages: [{ role: 'them', text: 'what kinda stuff do u watch' }],
    replyTo: 'what kinda stuff do u watch',
    chatContext: { dominantLang: 'en' },
  });
  assert.strictEqual(outRes.ok, true);
  assert.strictEqual(outRes.targetCode, 'en');
  assert.strictEqual(outRes.translated, 'Yeah, I really enjoy sci-fi movies!');
  assert.strictEqual(outRes.alt, 'Totally, love sci-fi!');
  assert.ok(outRes.backVi.includes('khoa học viễn tưởng'));
  assert.ok(outRes.altBackVi.length > 0);
  const outBody = JSON.parse(fetchCalls[fetchCalls.length - 1].opts.body);
  assert.ok(outBody.messages[0].content.includes('CHAMELEON STYLE MIRRORING'));

  // Refine Outgoing (1-click polish)
  const refRes = await Bg.handleRefineOutgoing({
    draft: 'Comedies, dramas, Marvel. What do you usually watch?',
    viSource: 'Hài, tâm lý, mavel. Còn bạn hay xem phim gì?',
    instruction: 'shorter',
    targetLang: 'en',
    vibe: 'casual',
  });
  assert.strictEqual(refRes.ok, true);
  assert.strictEqual(refRes.translated, 'Comedies, dramas, Marvel. U?');
  assert.ok(refRes.backVi.includes('Marvel'));

  // Smart Reply Suggestions
  const sugRes = await Bg.handleSuggestReplies({
    targetLang: 'en',
    vibe: 'playful',
    recentMessages: [{ role: 'them', text: 'what kinda stuff do u watch' }],
    chatContext: { dominantLang: 'en' },
  });
  assert.strictEqual(sugRes.ok, true);
  assert.strictEqual(sugRes.suggestions.length, 3);
  assert.ok(sugRes.suggestions[0].label && sugRes.suggestions[0].vi && sugRes.suggestions[0].foreign);

  // Slang Explainer + Caching
  const expBefore = fetchCalls.length;
  const expRes1 = await Bg.handleExplainMessage({
    text: 'idk u seem fun to talk to ig',
    detectedLang: 'en',
    translatedVi: 'không biết nữa, chắc tại thấy nói chuyện với bạn khá vui',
  });
  assert.strictEqual(expRes1.ok, true);
  assert.strictEqual(expRes1.explanation.slang.length, 2);
  assert.strictEqual(fetchCalls.length, expBefore + 1);
  const expRes2 = await Bg.handleExplainMessage({
    text: 'idk u seem fun to talk to ig',
    detectedLang: 'en',
  });
  assert.strictEqual(expRes2.ok, true);
  assert.strictEqual(expRes2.cached, true);
  assert.strictEqual(fetchCalls.length, expBefore + 1);

  // Google outgoing fallback includes backVi
  await Bg.saveSettings({ engine: 'google' });
  const gOutRes = await Bg.handleTranslateOutgoing({ text: 'Xin chào', targetLang: 'en' });
  assert.strictEqual(gOutRes.ok, true);
  assert.strictEqual(gOutRes.engine, 'google');
  assert.ok(gOutRes.backVi.length > 0);
  await Bg.saveSettings({ engine: 'auto' });

  // Multi-model Groq failover: qwen returns 429 -> fails over to openai/gpt-oss-120b!
  await Bg.clearCache();
  await Bg.saveSettings({ groqModel: 'qwen/qwen3.8-27b', geminiApiKey: '' });
  mockFetchMode = 'qwen_429_failover';
  const failoverRes = await Bg.handleTranslateOutgoing({ text: 'Hài, tâm lý, mavel', targetLang: 'en' });
  assert.strictEqual(failoverRes.ok, true);
  assert.strictEqual(failoverRes.engine, 'groq');
  assert.strictEqual(failoverRes.modelUsed, 'openai/gpt-oss-120b');

  // v3.1.0 checks: DEFAULT_SETTINGS + parseApiKeys + parseRateLimitWaitMs
  assert.strictEqual(Bg.DEFAULT_SETTINGS.studioLiveTranslate, false);
  assert.strictEqual(Bg.DEFAULT_SETTINGS.geminiModel, 'gemini-flash-lite-latest');
  assert.deepStrictEqual(Bg.parseApiKeys('k1, k2; k3\nk1'), ['k1', 'k2', 'k3']);
  assert.strictEqual(Bg.parseRateLimitWaitMs('Please try again in 14m24s.', 0), 864000);
  assert.strictEqual(Bg.parseRateLimitWaitMs('Please try again in 90m.', 0), 20 * 60 * 1000);

  // Multi-key Groq rotation (key 1 returns 429 -> key 2 succeeds!)
  await Bg.clearCache();
  await Bg.saveSettings({ groqApiKey: 'gsk_key_1, gsk_key_2', groqModel: 'openai/gpt-oss-20b', geminiApiKey: '' });
  mockFetchMode = 'key1_429';
  const rotRes = await Bg.handleTranslateBatch({
    items: [{ id: 1, kind: 'dm', text: 'Multi-key rotation test', detectedLang: 'en', confidence: 0.9 }],
  });
  assert.strictEqual(rotRes.ok, true);
  assert.strictEqual(rotRes.results[1].engine, 'groq');

  // Groq 429 across ALL Groq models/keys -> automatic failover to Google Gemini!
  await Bg.clearCache();
  await Bg.saveSettings({ groqApiKey: 'gsk_exhausted', geminiApiKey: 'AIzaTestGemini', engine: 'auto', geminiModel: 'gemini-flash-lite-latest' });
  mockFetchMode = 'groq_429';
  const gemFailoverRes = await Bg.handleTranslateBatch({
    items: [{ id: 5, kind: 'dm', text: 'Groq exhausted -> Gemini rescues', detectedLang: 'en', confidence: 0.9 }],
  });
  assert.strictEqual(gemFailoverRes.ok, true);
  assert.strictEqual(gemFailoverRes.results[5].engine, 'gemini');
  assert.strictEqual(gemFailoverRes.results[5].vi, 'Tin dịch bằng Gemini AI');

  // Direct engine: 'gemini' outgoing + TEST_GEMINI_KEY
  await Bg.clearCache();
  await Bg.saveSettings({ engine: 'gemini', geminiApiKey: 'AIzaTestGemini, AIzaBackupGemini' });
  const gemKeyTest = await Bg.handleTestGeminiKey({ geminiApiKey: 'AIzaTestGemini, AIzaBackupGemini' });
  assert.strictEqual(gemKeyTest.ok, true);
  assert.strictEqual(gemKeyTest.keyCount, 2);
  assert.ok(gemKeyTest.models.includes('gemini-flash-lite-latest'));

  const gemOutRes = await Bg.handleTranslateOutgoing({ text: 'Mình mê phim viễn tưởng', targetLang: 'en' });
  assert.strictEqual(gemOutRes.ok, true);
  assert.strictEqual(gemOutRes.engine, 'gemini');
  assert.strictEqual(gemOutRes.translated, 'Hey, love sci-fi! (Gemini)');

  // 429 across ALL Groq AND Gemini -> fallback to Google
  await Bg.clearCache();
  await Bg.saveSettings({ engine: 'auto', groqApiKey: 'gsk_limit_final', groqModel: 'qwen/qwen3.8-27b', geminiApiKey: 'AIzaLimitFinal' });
  mockFetchMode = 'all_429';
  const rlRes = await Bg.handleTranslateBatch({
    items: [{ id: 5, kind: 'tweet', text: 'Rate limited tweet', detectedLang: 'en', confidence: 0.85 }],
  });
  assert.strictEqual(rlRes.ok, true);
  assert.strictEqual(rlRes.statusNote, 'rate_limited');
  assert.strictEqual(rlRes.results[5].vi, 'Chào bạn (Google)');

  console.log('   OK');
  console.log('\nALL TESTS PASSED!');
})();
