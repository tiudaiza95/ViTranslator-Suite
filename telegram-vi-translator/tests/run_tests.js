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
assert.ok(manifest.host_permissions.includes('https://generativelanguage.googleapis.com/*'));
assert.deepStrictEqual(manifest.content_scripts[0].css, ['content.css', 'studio.css']);
assert.deepStrictEqual(manifest.content_scripts[0].js, ['lang_detector.js', 'tokenizer.js', 'studio.js', 'content.js']);
for (const size of ['16', '48', '128']) {
  assert.ok(fs.existsSync(path.join(ROOT, manifest.icons[size])), `Missing icon ${size}`);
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

// Accented & unaccented Vietnamese vs non-false-positive foreign sentences
assert.strictEqual(Detector.detectTextLanguage('Xin chào mọi người, mình mới vào nhóm nhé!').isVietnamese, true);
assert.strictEqual(Detector.detectTextLanguage('chao ban, minh muon hoi ve cai nay duoc khong').isVietnamese, true);
assert.strictEqual(Detector.detectTextLanguage('ae kiem tra gium minh voi, sao ko vao duoc').isVietnamese, true);
assert.strictEqual(Detector.detectTextLanguage('Welcome to Việt Nam! Please register to claim bonus.').isVietnamese, false);
assert.strictEqual(Detector.detectTextLanguage('Can you go in to check the link now?').isVietnamese, false);
assert.strictEqual(Detector.detectTextLanguage('Apa kabar semua, sudah makan belum?').isVietnamese, false);

// Mixed / code-switched detection
const mixedDet = Detector.detectTextLanguage('兄弟们 check this new airdrop claim link now!');
assert.strictEqual(mixedDet.isMixed, true);
assert.ok(mixedDet.languages.includes('zh-CN'));
assert.ok(mixedDet.languages.includes('en'));

// Domain detection
assert.strictEqual(Detector.detectDomainHint('Claim your token airdrop before snapshot ends!').domain, 'tech_crypto');
assert.strictEqual(Detector.detectDomainHint('兄弟们今天可以上车这个空投合约吗？').domain, 'tech_crypto');
assert.strictEqual(Detector.detectDomainHint('Official announcement: scheduled maintenance notice.').domain, 'formal');

// Bayesian per-chat profiler: independent forum topics & Kanji disambiguation
const profiler = Detector.createChatLanguageProfiler();
const jaTopic = '#-10012345_1';
const zhTopic = '#-10012345_2';
const vnGroup = '#-10099999';

profiler.observe(jaTopic, 'これは日本語のテストグループです。よろしくお願いします！');
profiler.observe(jaTopic, '下のボタンをクリックして報酬を受け取ってください。');
profiler.observe(zhTopic, '欢迎来到中文交流群，大家一起讨论空投项目！');
profiler.observe(zhTopic, '请先绑定钱包再点击领取奖励按钮。');
profiler.observe(vnGroup, 'Chào anh em, hôm nay có kèo nào mới không mọi người?');
profiler.observe(vnGroup, 'Mọi người kiểm tra lại ví giúp mình nhé.');

assert.strictEqual(profiler.getProfile(jaTopic).dominantLang, 'ja');
assert.strictEqual(profiler.getProfile(zhTopic).dominantLang, 'zh-CN');
assert.strictEqual(profiler.getProfile(zhTopic).domainHint, 'tech_crypto');
assert.strictEqual(profiler.getProfile(vnGroup).dominantLang, 'vi');

// Ambiguous pure-Kanji "了解" resolves to ja in jaTopic and zh-CN in zhTopic
assert.strictEqual(Detector.detectTextLanguage('了解', { chatProfile: profiler.getProfile(jaTopic) }).lang, 'ja');
assert.strictEqual(Detector.detectTextLanguage('了解', { chatProfile: profiler.getProfile(zhTopic) }).lang, 'zh-CN');

// Short chat loanwords ("ok", "check") skipped in VN group, NOT skipped in EN group
const enGroup = '#-10077777';
profiler.observe(enGroup, 'Welcome to our English trading community!');
assert.strictEqual(Detector.shouldSkipForChat('ok check', 'message', profiler.getProfile(vnGroup)).skip, true);
assert.strictEqual(Detector.shouldSkipForChat('Please check your email for verification.', 'message', profiler.getProfile(vnGroup)).skip, false);
assert.strictEqual(Detector.shouldSkipForChat('check', 'button', profiler.getProfile(enGroup)).skip, false);

// Exponential decay adapts when a group switches from English to Chinese
const switchGroup = '#-10055555';
profiler.observe(switchGroup, 'Hello everyone, this group starts in English.');
assert.strictEqual(profiler.getProfile(switchGroup).dominantLang, 'en');
for (let i = 0; i < 6; i++) {
  profiler.observe(switchGroup, '现在群里全部改成中文讨论了，请注意查看公告！');
}
assert.strictEqual(profiler.getProfile(switchGroup).dominantLang, 'zh-CN');

// Outgoing language resolution
assert.strictEqual(profiler.resolveOutgoingLang(zhTopic).code, 'zh-CN');
assert.strictEqual(profiler.resolveOutgoingLang(jaTopic).code, 'ja');
assert.strictEqual(profiler.resolveOutgoingLang(vnGroup, 'English').code, 'en');

// Per-chat pronoun mode persistence
assert.strictEqual(profiler.getPronounMode(jaTopic), 'auto');
profiler.setPronounMode(jaTopic, 'anh_em');
assert.strictEqual(profiler.getPronounMode(jaTopic), 'anh_em');
const exportedProfiles = profiler.exportState(50);
const restoredProfiler = Detector.createChatLanguageProfiler(exportedProfiles);
assert.strictEqual(restoredProfiler.getPronounMode(jaTopic), 'anh_em');
console.log('   OK');

// ---- 3. Minimal DOM shim for testing tokenizer.js ----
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
  toggle(name, force) {
    if (force === undefined) {
      if (this._set.has(name)) this._set.delete(name);
      else this._set.add(name);
    } else if (force) {
      this._set.add(name);
    } else {
      this._set.delete(name);
    }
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

// ---- 4. Test tokenizer.js ----
console.log('3. Running Tokenizer unit tests...');
assert.strictEqual(Tokenizer.isLikelyVietnamese('Xin chào mọi người, mình mới vào nhóm nhé!'), true);
assert.strictEqual(Tokenizer.isLikelyVietnamese('Welcome to Việt Nam! Please register to claim bonus.'), false);
assert.strictEqual(Tokenizer.isLikelyVietnamese('Best Hà Nội food tour with amazing street views and local guides'), false);
assert.strictEqual(Tokenizer.isLikelyVietnamese('Café con leche y música española'), false);
assert.strictEqual(Tokenizer.isLikelyVietnamese('Привет! Нажмите кнопку ниже, чтобы продолжить.'), false);
assert.strictEqual(Tokenizer.isLikelyVietnamese('Привет! Нажмите кнопку ниже để tiếp tục?'), false);

assert.strictEqual(Tokenizer.shouldSkipTranslation('https://t.me/mychannel', 'message'), true);
assert.strictEqual(Tokenizer.shouldSkipTranslation('/start', 'message'), true);
assert.strictEqual(Tokenizer.shouldSkipTranslation('0x1234567890abcdef123456', 'message'), true);
assert.strictEqual(Tokenizer.shouldSkipTranslation('⚙️ Settings', 'button'), false);
assert.strictEqual(Tokenizer.shouldSkipTranslation('Claim Reward', 'button'), false);
assert.strictEqual(Tokenizer.shouldSkipTranslation('Xin chào bạn nhé', 'message'), true);

const host = new MockElement('div', { class: 'text-content clearfix with-meta' });
const emojiImg = new MockElement('img', { class: 'emoji', alt: '🚀' });
const linkCmd = new MockElement('a', { class: 'text-entity-link', href: '/start' });
linkCmd.textContent = '/start';
const linkClaim = new MockElement('a', { class: 'text-entity-link', href: 'https://alpha.io/claim' });
linkClaim.textContent = 'Claim Airdrop';
const codeEl = new MockElement('code', { class: 'text-entity-code' });
codeEl.textContent = 'ALPHA-9920';
const metaEl = new MockElement('span', { class: 'MessageMeta' });
metaEl.textContent = '21:40';

host.appendChild(emojiImg);
host.appendChild(new MockNode(3, ' Welcome! Click '));
host.appendChild(linkCmd);
host.appendChild(new MockNode(3, ' or '));
host.appendChild(linkClaim);
host.appendChild(new MockElement('br'));
host.appendChild(new MockNode(3, 'Code: '));
host.appendChild(codeEl);
host.appendChild(metaEl);

const extracted = Tokenizer.extractTokenizedContent(host);
assert.ok(!extracted.tokenizedText.includes('21:40'), 'Must ignore .MessageMeta');
assert.strictEqual(
  extracted.tokenizedText,
  '🚀 Welcome! Click [[T0]] or <e1>Claim Airdrop</e1>\nCode: [[T2]]'
);
assert.strictEqual(extracted.tokens.length, 3);

const frag = Tokenizer.buildSafeTranslatedFragment(
  '🚀 Chào mừng! Nhấn [[ T0 ]] hoặc < e1 >Nhận Airdrop< /e1 >\nMã <script>alert(1)</script>: [[T2]]',
  extracted.tokens
);
const container = new MockElement('div');
container.appendChild(frag);
assert.strictEqual(
  container.textContent,
  '🚀 Chào mừng! Nhấn /start hoặc Nhận AirdropMã <script>alert(1)</script>: ALPHA-9920'
);
const hasScriptEl = container.childNodes.some((n) => n.nodeType === 1 && n.tagName === 'SCRIPT');
assert.strictEqual(hasScriptEl, false);
const renderedLinks = container.childNodes.filter((n) => n.nodeType === 1 && n.tagName === 'A');
assert.strictEqual(renderedLinks.length, 2);
renderedLinks[1].click();
assert.strictEqual(linkClaim.clickedCount, 1);

const fragRecovered = Tokenizer.buildSafeTranslatedFragment(
  'Chào mừng! Nhấn hoặc Nhận Airdrop',
  extracted.tokens
);
const recContainer = new MockElement('div');
recContainer.appendChild(fragRecovered);
assert.ok(recContainer.textContent.includes('/start'));
assert.ok(recContainer.textContent.includes('ALPHA-9920'));
console.log('   OK');

// ---- 5. Test background.js (Context-aware Groq batching, lang caching, outgoing auto, fallback) ----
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
            { id: 'canopylabs/orpheus-v1-english' },
            { id: 'openai/gpt-oss-safeguard-20b' },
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
    if (mockFetchMode === 'groq_400_json_fmt') {
      if (bodyObj.response_format) {
        return {
          ok: false,
          status: 400,
          headers: { get: () => '0' },
          async text() {
            return 'response_format json_object unsupported';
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
                  content: '```json\n{"translations":[{"id":1,"lang":"en","vi":"Xin chào nhóm"}]}\n```',
                },
              },
            ],
          };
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
                    best: 'Hey all, how to claim?',
                    alt: 'How to claim?',
                    backVi: 'Mọi người ơi, nhận thưởng sao vậy?',
                    altBackVi: 'Nhận thế nào?',
                    note: 'Đã rút gọn.',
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
      if (sysMsg.includes('Simplified Chinese')) {
        return {
          ok: true,
          status: 200,
          async json() {
            return {
              choices: [
                {
                  message: {
                    content: JSON.stringify({
                      best: '大家好，请问怎么领取空投？',
                      alt: '请问怎么领空投？',
                      backVi: 'Chào mọi người, xin hỏi cách nhận airdrop?',
                      altBackVi: 'Xin hỏi nhận airdrop sao ạ?',
                      note: '',
                      warning: '',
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
                    best: 'Hello everyone, how do I claim?',
                    alt: 'Hey all, how to claim?',
                    backVi: 'Chào mọi người, nhận thưởng thế nào ạ?',
                    altBackVi: 'Chào mọi người, nhận sao vậy?',
                    note: '',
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
                      { label: '😊 Thân mật', vi: 'Cảm ơn admin nhiều nhé!', foreign: 'Thanks a lot admin!' },
                      { label: '❓ Hỏi lại', vi: 'Khi nào thì bắt đầu snapshot vậy ạ?', foreign: 'When does the snapshot start?' },
                      { label: '😄 Hài hước', vi: 'Vào kèo lẹ kẻo lỡ chuyến tàu haha', foreign: 'Hopping on before the train leaves lol' },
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
                    summary: 'Người này đang rủ anh em vào kèo sớm.',
                    slang: [{ term: 'LFG', meaning: "Let's f***ing go (Chiến thôi!)" }],
                    tip: 'Có thể đáp lại bằng "LFG!" hoặc hỏi thêm link chi tiết.',
                  }),
                },
              },
            ],
          };
        },
      };
    }

    const userPayload = JSON.parse(bodyObj.messages[1].content);
    const firstItem = userPayload.items[0];
    if (firstItem && firstItem.text === '了解') {
      const langOut = firstItem.lang === 'ja' ? 'ja' : 'zh-CN';
      const viOut = langOut === 'ja' ? 'Đã hiểu (Nhật)' : 'Đã rõ (Trung)';
      return {
        ok: true,
        status: 200,
        async json() {
          return {
            choices: [{ message: { content: JSON.stringify({ translations: [{ id: firstItem.id, lang: langOut, vi: viOut }] }) } }],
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
                    { id: 1, lang: 'en', vi: 'Chào mừng vào nhóm!' },
                    { id: 2, lang: 'en', vi: 'Cài đặt' },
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
    return {
      ok: true,
      status: 200,
      async json() {
        return [[['Chào bạn (Google)', 'Hello', null, null, 1]], null, 'en'];
      },
    };
  }
  throw new Error('Unexpected fetch url: ' + url);
};

const Bg = require(path.join(ROOT, 'background.js'));

(async () => {
  // Default preconfigured Groq key & qwen/qwen3.8-27b + auto tone/outgoing
  const defSettings = await Bg.getSettings();
  assert.strictEqual(defSettings.groqModel, 'qwen/qwen3.8-27b');
  assert.strictEqual(defSettings.tone, 'auto');
  assert.strictEqual(defSettings.outgoingTargetLang, 'auto');
  assert.strictEqual(defSettings.groqApiKey, '');

  // Dynamic tone resolution
  assert.strictEqual(Bg.resolveEffectiveTone('auto', { domainHint: 'tech_crypto' }), 'tech_crypto');
  assert.strictEqual(Bg.resolveEffectiveTone('formal', { domainHint: 'tech_crypto' }), 'formal');

  // Google source language parameter resolution
  assert.strictEqual(Bg.resolveGoogleSourceParam({ detectedLang: 'zh-CN', confidence: 0.9, isMixed: false }), 'zh-CN');
  assert.strictEqual(Bg.resolveGoogleSourceParam({ detectedLang: 'zh-CN', confidence: 0.9, isMixed: true }), 'auto');
  assert.strictEqual(Bg.resolveGoogleSourceParam({ detectedLang: 'en', confidence: 0.5, isMixed: false }), 'auto');

  // Test <think> tag stripping & lang parsing in JSON parser
  const parsedThink = Bg.parseGroqBatchJson('<think>reasoning...</think>{"translations":[{"id":0,"lang":"zh","vi":"Xin chào"}]}');
  assert.strictEqual(parsedThink.get(0).vi, 'Xin chào');
  assert.strictEqual(parsedThink.get(0).lang, 'zh-CN');

  // Without Groq key -> uses Google Translate
  await Bg.saveSettings({ groqApiKey: '' });
  let res = await Bg.handleTranslateBatch({
    items: [{ id: 1, kind: 'message', text: 'Hello', detectedLang: 'en', confidence: 0.85 }],
  });
  assert.strictEqual(res.ok, true);
  assert.strictEqual(res.results[1].vi, 'Chào bạn (Google)');
  assert.strictEqual(res.results[1].lang, 'en');
  assert.strictEqual(res.results[1].engine, 'google');
  assert.ok(fetchCalls[fetchCalls.length - 1].url.includes('sl=en'));

  // With Groq key -> passes chatContext + contextSnippets & returns verified lang
  await Bg.saveSettings({ groqApiKey: 'gsk_test_123', groqModel: 'qwen/qwen3.8-27b' });
  const prevCount = fetchCalls.length;
  res = await Bg.handleTranslateBatch({
    chatContext: { chatId: '#-1001', chatTitle: 'Alpha Airdrop', dominantLang: 'en', domainHint: 'tech_crypto' },
    contextSnippets: ['GM everyone!'],
    items: [
      { id: 1, kind: 'message', text: 'Welcome to group!', detectedLang: 'en', confidence: 0.9 },
      { id: 2, kind: 'button', text: 'Settings', detectedLang: 'en', confidence: 0.85 },
    ],
  });
  assert.strictEqual(res.ok, true);
  assert.strictEqual(res.results[1].vi, 'Chào mừng vào nhóm!');
  assert.strictEqual(res.results[1].lang, 'en');
  assert.strictEqual(res.results[2].vi, 'Cài đặt');
  assert.strictEqual(fetchCalls.length, prevCount + 1);
  const lastBody = JSON.parse(fetchCalls[fetchCalls.length - 1].opts.body);
  assert.ok(lastBody.messages[0].content.includes('Alpha Airdrop'));
  assert.ok(lastBody.messages[1].content.includes('GM everyone!'));

  // Repeat call hits cache -> 0 new fetch calls!
  const beforeCacheCount = fetchCalls.length;
  const cachedRes = await Bg.handleTranslateBatch({
    chatContext: { domainHint: 'tech_crypto' },
    items: [{ id: 9, kind: 'button', text: 'Settings', detectedLang: 'en' }],
  });
  assert.strictEqual(cachedRes.results[9].vi, 'Cài đặt');
  assert.strictEqual(cachedRes.results[9].cached, true);
  assert.strictEqual(fetchCalls.length, beforeCacheCount);

  // Cache separation by source language ("了解" in ja vs zh-CN must NOT collide!)
  const jaRes = await Bg.handleTranslateBatch({
    items: [{ id: 11, kind: 'message', text: '了解', detectedLang: 'ja', confidence: 0.8 }],
  });
  const zhRes = await Bg.handleTranslateBatch({
    items: [{ id: 12, kind: 'message', text: '了解', detectedLang: 'zh-CN', confidence: 0.8 }],
  });
  assert.strictEqual(jaRes.results[11].vi, 'Đã hiểu (Nhật)');
  assert.strictEqual(zhRes.results[12].vi, 'Đã rõ (Trung)');

  // Outgoing translation auto-targets chat's dominant language (Simplified Chinese!)
  const outZh = await Bg.handleTranslateOutgoing({
    text: 'Chào mọi người, nhận airdrop thế nào?',
    targetLang: 'auto',
    chatContext: { dominantLang: 'zh-CN' },
  });
  assert.strictEqual(outZh.ok, true);
  assert.strictEqual(outZh.targetCode, 'zh-CN');
  assert.strictEqual(outZh.translated, '大家好，请问怎么领取空投？');

  // Studio shouldAutoTranslateComposerText tests
  const Studio = require(path.join(ROOT, 'studio.js'));
  assert.strictEqual(Studio.shouldAutoTranslateComposerText('Hài, tâm lý, mavel', 'en', '', Detector), true);
  assert.strictEqual(Studio.shouldAutoTranslateComposerText('chao ban, ban dang lam gi the', 'en', '', Detector), true);
  assert.strictEqual(Studio.shouldAutoTranslateComposerText('mostly comedies and marvel movies', 'en', '', Detector), false);
  assert.strictEqual(Studio.shouldAutoTranslateComposerText('/start', 'en', '', Detector), false);

  // Outgoing explicit English + rich fields + Refine + Failover
  const outRes = await Bg.handleTranslateOutgoing({ text: 'Xin chào, nhận thưởng thế nào?', targetLang: 'en' });
  assert.strictEqual(outRes.ok, true);
  assert.strictEqual(outRes.translated, 'Hello everyone, how do I claim?');
  assert.strictEqual(outRes.alt, 'Hey all, how to claim?');
  assert.ok(outRes.backVi.length > 0);
  assert.ok(outRes.altBackVi.length > 0);

  assert.strictEqual(Bg.resolveReasoningEffort('qwen/qwen3.8-27b'), 'none');
  assert.strictEqual(Bg.resolveReasoningEffort('openai/gpt-oss-120b'), 'low');
  assert.strictEqual(Bg.parseCustomGlossary('GM = Chào buổi sáng').pairs.length, 1);

  const refRes = await Bg.handleRefineOutgoing({
    draft: 'Hello everyone, how do I claim?',
    viSource: 'Xin chào, nhận thưởng thế nào?',
    instruction: 'shorter',
    targetLang: 'en',
  });
  assert.strictEqual(refRes.ok, true);
  assert.strictEqual(refRes.translated, 'Hey all, how to claim?');

  // Multi-model failover: qwen returns 429 -> succeeds via openai/gpt-oss-120b
  await Bg.saveSettings({ groqModel: 'qwen/qwen3.8-27b' });
  mockFetchMode = 'qwen_429_failover';
  const foRes = await Bg.handleTranslateOutgoing({ text: 'Xin chào', targetLang: 'en' });
  assert.strictEqual(foRes.ok, true);
  assert.strictEqual(foRes.engine, 'groq');
  assert.strictEqual(foRes.modelUsed, 'openai/gpt-oss-120b');
  mockFetchMode = 'groq_ok';
  await Bg.saveSettings({ groqModel: 'qwen/qwen3.8-27b' });

  // Smart Reply Suggestions + Slang Explainer
  const sugRes = await Bg.handleSuggestReplies({
    targetLang: 'en',
    vibe: 'tech',
    recentMessages: [{ role: 'them', text: 'LFG airdrop live now!' }],
    chatContext: { dominantLang: 'en' },
  });
  assert.strictEqual(sugRes.ok, true);
  assert.strictEqual(sugRes.suggestions.length, 3);

  const expBefore = fetchCalls.length;
  const expRes1 = await Bg.handleExplainMessage({ text: 'LFG!', detectedLang: 'en' });
  assert.strictEqual(expRes1.ok, true);
  assert.strictEqual(expRes1.explanation.slang[0].term, 'LFG');
  const expRes2 = await Bg.handleExplainMessage({ text: 'LFG!', detectedLang: 'en' });
  assert.strictEqual(expRes2.cached, true);
  assert.strictEqual(fetchCalls.length, expBefore + 1);

  // Key testing & model filtering
  const keyTest = await Bg.handleTestGroqKey({ groqApiKey: 'gsk_test_123' });
  assert.strictEqual(keyTest.ok, true);
  assert.deepStrictEqual(keyTest.models, ['openai/gpt-oss-120b', 'qwen/qwen3.8-27b']);

  // 400 response_format fallback retry
  await Bg.clearCache();
  mockFetchMode = 'groq_400_json_fmt';
  const retryRes = await Bg.handleTranslateBatch({
    items: [{ id: 1, kind: 'message', text: 'Hello group', detectedLang: 'en' }],
  });
  assert.strictEqual(retryRes.ok, true);
  assert.strictEqual(retryRes.results[1].vi, 'Xin chào nhóm');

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
    items: [{ id: 1, kind: 'message', text: 'Multi-key rotation test', detectedLang: 'en', confidence: 0.9 }],
  });
  assert.strictEqual(rotRes.ok, true);
  assert.strictEqual(rotRes.results[1].engine, 'groq');

  // Groq 429 across ALL Groq models/keys -> automatic failover to Google Gemini!
  await Bg.clearCache();
  await Bg.saveSettings({ groqApiKey: 'gsk_exhausted', geminiApiKey: 'AIzaTestGemini', engine: 'auto', geminiModel: 'gemini-flash-lite-latest' });
  mockFetchMode = 'groq_429';
  const gemFailoverRes = await Bg.handleTranslateBatch({
    items: [{ id: 5, kind: 'message', text: 'Groq exhausted -> Gemini rescues', detectedLang: 'en', confidence: 0.9 }],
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

  // 429 rate limit across all Groq AND Gemini -> auto fallback to Google
  await Bg.clearCache();
  await Bg.saveSettings({ engine: 'auto', groqApiKey: 'gsk_limit_final', groqModel: 'qwen/qwen3.8-27b', geminiApiKey: 'AIzaLimitFinal' });
  mockFetchMode = 'all_429';
  const rlRes = await Bg.handleTranslateBatch({
    items: [{ id: 5, kind: 'message', text: 'Rate limited text', detectedLang: 'en', confidence: 0.8 }],
  });
  assert.strictEqual(rlRes.ok, true);
  assert.strictEqual(rlRes.statusNote, 'rate_limited');
  assert.strictEqual(rlRes.results[5].vi, 'Chào bạn (Google)');

  console.log('   OK');
  console.log('\nALL TESTS PASSED!');
})();
