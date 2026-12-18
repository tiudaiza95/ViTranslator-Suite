(function (globalScope) {
  'use strict';

  const LANG_META = {
    auto: { code: 'auto', shortLabel: 'AUTO', flag: '🌐', viName: 'Tự động', groqName: 'Auto', googleCode: 'auto' },
    vi: { code: 'vi', shortLabel: 'VI', flag: '🇻🇳', viName: 'Tiếng Việt', groqName: 'Vietnamese', googleCode: 'vi' },
    en: { code: 'en', shortLabel: 'EN', flag: '🇬🇧', viName: 'Tiếng Anh', groqName: 'English', googleCode: 'en' },
    'zh-CN': { code: 'zh-CN', shortLabel: 'ZH', flag: '🇨🇳', viName: 'Tiếng Trung (Giản thể)', groqName: 'Simplified Chinese (简体中文)', googleCode: 'zh-CN' },
    'zh-TW': { code: 'zh-TW', shortLabel: 'TW', flag: '🇹🇼', viName: 'Tiếng Trung (Phồn thể)', groqName: 'Traditional Chinese (繁體中文)', googleCode: 'zh-TW' },
    ja: { code: 'ja', shortLabel: 'JA', flag: '🇯🇵', viName: 'Tiếng Nhật', groqName: 'Japanese (日本語)', googleCode: 'ja' },
    ko: { code: 'ko', shortLabel: 'KO', flag: '🇰🇷', viName: 'Tiếng Hàn', groqName: 'Korean (한국어)', googleCode: 'ko' },
    ru: { code: 'ru', shortLabel: 'RU', flag: '🇷🇺', viName: 'Tiếng Nga', groqName: 'Russian (Русский)', googleCode: 'ru' },
    uk: { code: 'uk', shortLabel: 'UK', flag: '🇺🇦', viName: 'Tiếng Ukraine', groqName: 'Ukrainian (Українська)', googleCode: 'uk' },
    es: { code: 'es', shortLabel: 'ES', flag: '🇪🇸', viName: 'Tiếng Tây Ban Nha', groqName: 'Spanish (Español)', googleCode: 'es' },
    fr: { code: 'fr', shortLabel: 'FR', flag: '🇫🇷', viName: 'Tiếng Pháp', groqName: 'French (Français)', googleCode: 'fr' },
    de: { code: 'de', shortLabel: 'DE', flag: '🇩🇪', viName: 'Tiếng Đức', groqName: 'German (Deutsch)', googleCode: 'de' },
    pt: { code: 'pt', shortLabel: 'PT', flag: '🇵🇹', viName: 'Tiếng Bồ Đào Nha', groqName: 'Portuguese (Português)', googleCode: 'pt' },
    id: { code: 'id', shortLabel: 'ID', flag: '🇮🇩', viName: 'Tiếng Indonesia', groqName: 'Indonesian (Bahasa Indonesia)', googleCode: 'id' },
    tr: { code: 'tr', shortLabel: 'TR', flag: '🇹🇷', viName: 'Tiếng Thổ Nhĩ Kỳ', groqName: 'Turkish (Türkçe)', googleCode: 'tr' },
    th: { code: 'th', shortLabel: 'TH', flag: '🇹🇭', viName: 'Tiếng Thái', groqName: 'Thai (ไทย)', googleCode: 'th' },
    ar: { code: 'ar', shortLabel: 'AR', flag: '🇸🇦', viName: 'Tiếng Ả Rập', groqName: 'Arabic (العربية)', googleCode: 'ar' },
    it: { code: 'it', shortLabel: 'IT', flag: '🇮🇹', viName: 'Tiếng Ý', groqName: 'Italian (Italiano)', googleCode: 'it' },
    pl: { code: 'pl', shortLabel: 'PL', flag: '🇵🇱', viName: 'Tiếng Ba Lan', groqName: 'Polish (Polski)', googleCode: 'pl' },
    hi: { code: 'hi', shortLabel: 'HI', flag: '🇮🇳', viName: 'Tiếng Hindi', groqName: 'Hindi (हिन्दी)', googleCode: 'hi' },
  };

  const LANG_ALIASES = {
    auto: 'auto',
    vi: 'vi',
    vn: 'vi',
    vie: 'vi',
    vietnamese: 'vi',
    'vi-vn': 'vi',
    en: 'en',
    eng: 'en',
    english: 'en',
    'en-us': 'en',
    'en-gb': 'en',
    zh: 'zh-CN',
    'zh-cn': 'zh-CN',
    'zh-hans': 'zh-CN',
    zh_cn: 'zh-CN',
    'zh-sg': 'zh-CN',
    chinese: 'zh-CN',
    'simplified chinese': 'zh-CN',
    'chinese (simplified)': 'zh-CN',
    'zh-tw': 'zh-TW',
    'zh-hk': 'zh-TW',
    'zh-mo': 'zh-TW',
    'zh-hant': 'zh-TW',
    zh_tw: 'zh-TW',
    'traditional chinese': 'zh-TW',
    'chinese (traditional)': 'zh-TW',
    ja: 'ja',
    jp: 'ja',
    jpn: 'ja',
    japanese: 'ja',
    ko: 'ko',
    kr: 'ko',
    kor: 'ko',
    korean: 'ko',
    ru: 'ru',
    rus: 'ru',
    russian: 'ru',
    'ru-ru': 'ru',
    uk: 'uk',
    ua: 'uk',
    ukr: 'uk',
    ukrainian: 'uk',
    es: 'es',
    spa: 'es',
    spanish: 'es',
    fr: 'fr',
    fra: 'fr',
    fre: 'fr',
    french: 'fr',
    de: 'de',
    ger: 'de',
    deu: 'de',
    german: 'de',
    pt: 'pt',
    por: 'pt',
    portuguese: 'pt',
    'pt-br': 'pt',
    'pt-pt': 'pt',
    id: 'id',
    ind: 'id',
    indonesian: 'id',
    'bahasa indonesia': 'id',
    tr: 'tr',
    tur: 'tr',
    turkish: 'tr',
    th: 'th',
    tha: 'th',
    thai: 'th',
    ar: 'ar',
    ara: 'ar',
    arabic: 'ar',
    it: 'it',
    ita: 'it',
    italian: 'it',
    pl: 'pl',
    pol: 'pl',
    polish: 'pl',
    hi: 'hi',
    hin: 'hi',
    hindi: 'hi',
  };

  function normalizeLangCode(code) {
    if (!code || typeof code !== 'string') return 'auto';
    const raw = code.trim();
    if (LANG_META[raw]) return raw;
    const lower = raw.toLowerCase();
    if (LANG_ALIASES[lower]) return LANG_ALIASES[lower];
    const base = lower.split(/[-_]/)[0];
    if (LANG_ALIASES[base]) return LANG_ALIASES[base];
    return 'auto';
  }

  function getLangMeta(code) {
    const norm = normalizeLangCode(code);
    return LANG_META[norm] || LANG_META.auto;
  }

  // Script regexes
  const VN_UNIQUE_RE = /[đĐăĂơƠưƯạảấầẩẫậắằẳẵặẹẻẽếềểễệỉịọỏốồổỗộớờởỡợụủứừửữựỳỵỷỹ]/;
  const VN_ALL_ACCENTED_RE = /[àáảãạăằắẳẵặâầấẩẫậèéẻẽẹêềếểễệìíỉĩịòóỏõọôồốổỗộơờớởỡợùúủũụưừứửữựỳýỷỹỵđ]/i;

  // Simplified-only vs Traditional-only high-frequency Hanzi discriminators
  const ZH_SIMPLIFIED_CHARS = new Set(
    '这们为发国会学说时长经开关问见体对业东两个书买卖产亲仅从价众优传伤伦余佣儿党兰兴写军农决况准几凭击划刚创删别剂剑剧劝办务动劳势勋医华协单卫厂历压厌县参双变叙叶号后吓吗吨听启员响哑唤图圆圣场坏块坚报坛垫坠备复够头夺奋奖奥妈妇实审宝宠将专寻导层届属岁岂币师帮广庄庆库应废异张强归当录彻态怀忧总恋恶惊惨惯战戏户执扩扫扬扰护拟拥择挂损换据摆摇摊敌数斗断无显晓暂术机杀杂权条来极构标栈样桥检欢残汇沟没沪测济浅涨减游湾满点热爱爷状独猫献现画疗疯监盘着确礼离种积称稳穷竞笔签简类紧纠红约级纪纯纲纳纵线练组细终结给统继维网罗罢义联脑脸腾与举旧舰节范获药营万蓝虫虽虾补装观规视觉览计订认议讲许论设证评识诉词译试诗详语误请读课调谈谢负财责败账货质购贴贵费资赚赛赞赠赢轮转软轻载较达过运进远违连选遗还邮里铁错键门闪闭间阳阶队际陆难页顶项顺须领题额风飞饭饮馆马验鱼鸟鸡黄齐齿龙'
  );
  const ZH_TRADITIONAL_CHARS = new Set(
    '這們為發國會學說時長經開關問見體對業東兩個書買賣產親僅從價眾優傳傷倫餘傭兒黨蘭興寫軍農決況準幾憑擊劃剛創刪別劑劍劇勸辦務動勞勢勳醫華協單衛廠歷壓厭縣參雙變敘葉號後嚇嗎噸聽啟員響啞喚圖圓聖場壞塊堅報壇墊墜備複夠頭奪奮獎奧媽婦實審寶寵將專尋導層屆屬歲豈幣師幫廣莊慶庫應廢異張強歸當錄徹態懷憂總戀惡驚慘慣戰戲戶執擴掃揚擾護擬擁擇掛損換據擺搖攤敵數鬥斷無顯曉暫術機殺雜權條來極構標棧樣橋檢歡殘匯溝沒滬測濟淺漲減遊灣滿點熱愛爺狀獨貓獻現畫療瘋監盤著確禮離種積稱穩窮競筆簽簡類緊糾紅約級紀純綱納縱線練組細終結給統繼維網羅罷義聯腦臉騰與舉舊艦節範獲藥營萬藍蟲雖蝦補裝觀規視覺覽計訂認議講許論設證評識訴詞譯試詩詳語誤請讀課調談謝負財責敗賬貨質購貼貴費資賺賽讚贈贏輪轉軟輕載較達過運進遠違連選遺還郵裡鐵錯鍵門閃閉間陽階隊際陸難頁頂項順須領題額風飛飯飲館馬驗魚鳥雞黃齊齒龍'
  );

  const UK_ONLY_RE = /[іїєґІЇЄҐ]/g;
  const RU_ONLY_RE = /[ыэъёЫЭЪЁ]/g;

  // Unaccented Vietnamese Tier A: unmistakable Vietnamese words (avoid EN/ID/ES/FR collisions)
  const VI_UNACCENTED_TIER_A = new Set([
    'khong', 'duoc', 'nhung', 'nguoi', 'nhieu', 'chua', 'vay', 'nhe', 'roi', 'cua', 'voi',
    'trong', 'thay', 'biet', 'muon', 'gium', 'giup', 'nhom', 'tieng', 'viet', 'chac', 'khac',
    'phai', 'hoac', 'xuong', 'chuyen', 'thuong', 'duong', 'luon', 'truoc', 'ngay', 'khach',
    'huong', 'chuong', 'trinh', 'kiem', 'nhan', 'xong', 'chao', 'cung', 'nhau', 'viec', 'tien',
    'thang', 'tinh', 'thuc', 'chinh', 'xem', 'vao', 'gui', 'minh', 'nhanh', 'cham', 'duoi',
    'giua', 'nha', 'nghe', 'hieu', 'nho', 'lon', 'xai', 'dung', 'sai', 'hoi', 'mua', 'ban',
    'dang', 'nua', 'dau', 'sao', 'nao', 'the', 'qua', 'nay', 'kia', 'day', 'may', 'tui',
    'ong', 'ba', 'chung', 'khongg', 'duocj', 'ko', 'dc', 'ae', 'vkl', 'vcl', 'oke', 'okela',
  ]);
  // Subset strictly without ambiguous short English/ID words (`ban`, `may`, `day`, `the`, `qua`, `dang`, `ba`, `ong`, `ok`, `ae`, `ko`, `dc`, `nha`, `xem`)
  const VI_UNACCENTED_STRICT = new Set([
    'khong', 'duoc', 'nhung', 'nguoi', 'nhieu', 'chua', 'vay', 'nhe', 'roi', 'cua', 'voi',
    'trong', 'thay', 'biet', 'muon', 'gium', 'giup', 'nhom', 'tieng', 'viet', 'chac', 'khac',
    'phai', 'hoac', 'xuong', 'chuyen', 'thuong', 'duong', 'luon', 'truoc', 'ngay', 'khach',
    'huong', 'chuong', 'trinh', 'kiem', 'nhan', 'xong', 'chao', 'cung', 'nhau', 'viec', 'tien',
    'thang', 'tinh', 'thuc', 'chinh', 'vao', 'gui', 'minh', 'nhanh', 'cham', 'duoi', 'giua',
    'nghe', 'hieu', 'mua', 'xai', 'nho',
  ]);

  // Curated Latin language profiles: high-frequency function words + characteristic trigrams + unique diacritics
  const LATIN_PROFILES = {
    en: {
      words: new Set([
        'the', 'and', 'for', 'you', 'that', 'this', 'with', 'are', 'have', 'not', 'but', 'from',
        'they', 'will', 'what', 'your', 'can', 'just', 'all', 'get', 'has', 'was', 'were', 'when',
        'how', 'here', 'click', 'claim', 'start', 'back', 'next', 'settings', 'help', 'welcome',
        'please', 'before', 'after', 'about', 'there', 'their', 'which', 'would', 'could', 'should',
        'join', 'group', 'channel', 'wallet', 'reward', 'connect', 'send', 'balance', 'confirm',
        'cancel', 'yes', 'no', 'more', 'free', 'new', 'now', 'only', 'need', 'check', 'use', 'make',
        'in', 'to', 'of', 'on', 'is', 'it', 'at', 'by', 'or', 'as', 'an', 'be', 'do', 'we',
        'my', 'our', 'out', 'into', 'text', 'reply', 'quote', 'original', 'english', 'message',
        'hello', 'thanks', 'thank', 'update', 'notice', 'error', 'done', 'open', 'close', 'view',
      ]),
      trigrams: ['the', 'and', 'ing', 'ion', 'tio', 'ent', 'ati', 'for', 'her', 'ter', 'hat', 'tha', 'ere', 'ate', 'his', 'con', 'res', 'ver', 'all', 'ons', 'est', 'ith', 'you', 'our', 'ish', 'eng', 'ext', 'ote', 'ply', 'rig'],
      diacritics: null,
    },
    id: {
      words: new Set([
        'yang', 'dan', 'di', 'ini', 'itu', 'untuk', 'dengan', 'tidak', 'dari', 'ada', 'ke', 'akan',
        'bisa', 'juga', 'sudah', 'saya', 'kamu', 'kami', 'kita', 'karena', 'atau', 'kalau', 'jika',
        'apa', 'kabar', 'semua', 'selamat', 'terima', 'kasih', 'tolong', 'silakan', 'masuk', 'klik',
        'gabung', 'grup', 'dompet', 'hadiah', 'cara', 'bagaimana', 'mau', 'lagi', 'belum', 'banyak',
        'aja', 'bang', 'gan', 'bro', 'udah', 'gak', 'nggak', 'ya', 'nih', 'dong', 'yuk',
      ]),
      trigrams: ['ang', 'yan', 'kan', 'dan', 'ber', 'men', 'ter', 'pen', 'nya', 'eng', 'ada', 'ala', 'ara', 'ata', 'idak', 'dak', 'itu', 'ini', 'unt', 'ntu', 'tuk', 'kua'],
      diacritics: null,
    },
    es: {
      words: new Set([
        'que', 'de', 'el', 'la', 'los', 'las', 'en', 'por', 'para', 'con', 'una', 'uno', 'del',
        'como', 'pero', 'más', 'este', 'esta', 'esto', 'hola', 'gracias', 'buenos', 'días',
        'todos', 'grupo', 'bienvenidos', 'aquí', 'ahora', 'puede', 'puedes', 'hacer', 'quiero',
        'tengo', 'tienes', 'también', 'muy', 'bien', 'qué', 'cómo', 'cuándo', 'dónde', 'sí', 'sin',
        'sobre', 'entre', 'desde', 'hasta', 'porque', 'cuando', 'todo', 'nada', 'solo', 'únete',
      ]),
      trigrams: ['que', 'est', 'ent', 'ion', 'ado', 'ara', 'con', 'los', 'las', 'por', 'del', 'par', 'com', 'nte', 'cia', 'aci', 'mos', 'ero', 'ida', 'ien'],
      diacritics: /[ñ¿¡áéíóúü]/i,
      uniqueChars: /[ñ¿¡]/,
    },
    fr: {
      words: new Set([
        'le', 'la', 'les', 'de', 'des', 'du', 'un', 'une', 'et', 'est', 'en', 'pour', 'dans',
        'que', 'qui', 'avec', 'sur', 'pas', 'plus', 'vous', 'nous', 'ils', 'elles', 'bonjour',
        'merci', 'salut', 'bienvenue', 'groupe', 'comment', 'pourquoi', 'faire', 'tout', 'tous',
        'cette', 'sont', 'mais', 'aussi', 'très', 'bien', 'avoir', 'être', 'fait', 'peut', 'ici',
        'maintenant', 'rejoindre', 'cliquez', 'votre', 'notre', 'aux', 'ce', 'ces', 'oui', 'non',
      ]),
      trigrams: ['ent', 'les', 'que', 'des', 'ion', 'ait', 'tio', 'est', 'par', 'eur', 'ant', 'ons', 'men', 'ous', 'our', 'une', 'dan', 'ans', 'pou', 'ont'],
      diacritics: /[éèêëàâùûîïôçœæ]/i,
      uniqueChars: /[œçèêëàâùûîï]/i,
    },
    de: {
      words: new Set([
        'der', 'die', 'das', 'und', 'ist', 'in', 'zu', 'den', 'von', 'mit', 'für', 'auf', 'nicht',
        'ein', 'eine', 'einen', 'dem', 'des', 'ich', 'du', 'wir', 'ihr', 'sie', 'auch', 'als',
        'noch', 'wie', 'aber', 'oder', 'wenn', 'kann', 'hier', 'jetzt', 'hallo', 'danke', 'bitte',
        'willkommen', 'gruppe', 'klicken', 'weiter', 'zurück', 'einstellungen', 'guten', 'tag',
        'schon', 'sehr', 'mehr', 'alle', 'aus', 'bei', 'nach', 'über', 'unter', 'sind', 'haben',
      ]),
      trigrams: ['ich', 'ein', 'der', 'die', 'und', 'sch', 'cht', 'che', 'den', 'ung', 'gen', 'ver', 'ter', 'ber', 'ste', 'ine', 'ers', 'auf', 'mit', 'das'],
      diacritics: /[äöüß]/i,
      uniqueChars: /[ßäöü]/i,
    },
    pt: {
      words: new Set([
        'que', 'não', 'de', 'do', 'da', 'dos', 'das', 'em', 'para', 'com', 'uma', 'um', 'por',
        'mais', 'como', 'mas', 'foi', 'são', 'tem', 'você', 'vocês', 'olá', 'oi', 'obrigado',
        'obrigada', 'bom', 'dia', 'boa', 'grupo', 'aqui', 'agora', 'tudo', 'bem', 'fazer',
        'pode', 'entre', 'muito', 'também', 'seu', 'sua', 'seus', 'suas', 'isso', 'este', 'esta',
        'sim', 'sem', 'até', 'já', 'quando', 'onde', 'quem', 'clique', 'carteira', 'recompensa',
      ]),
      trigrams: ['que', 'ent', 'ção', 'ões', 'com', 'par', 'ara', 'dos', 'das', 'est', 'ado', 'nte', 'não', 'uma', 'con', 'por', 'ais', 'mos', 'ter', 'men'],
      diacritics: /[ãõçáàâéêíóôú]/i,
      uniqueChars: /[ãõ]/i,
    },
    tr: {
      words: new Set([
        'bir', 've', 'bu', 'da', 'de', 'için', 'ile', 'ne', 'var', 'çok', 'ama', 'ben', 'sen',
        'biz', 'siz', 'gibi', 'daha', 'kadar', 'olarak', 'nasıl', 'merhaba', 'selam', 'teşekkürler',
        'lütfen', 'hoş', 'geldiniz', 'grup', 'şimdi', 'burada', 'evet', 'hayır', 'tamam', 'geri',
        'ileri', 'ayarlar', 'bağla', 'cüzdan', 'ödül', 'tıkla', 'katıl', 'iyi', 'güzel', 'yok',
      ]),
      trigrams: ['lar', 'ler', 'bir', 'ini', 'yor', 'mek', 'mak', 'dan', 'den', 'eri', 'arı', 'dir', 'dık', 'bil', 'ile', 'için', 'gel', 'gör', 'ver', 'kal'],
      diacritics: /[ğışöüçİ]/,
      uniqueChars: /[ğışİ]/,
    },
    it: {
      words: new Set([
        'che', 'di', 'il', 'la', 'le', 'lo', 'gli', 'un', 'una', 'per', 'con', 'non', 'sono',
        'ciao', 'grazie', 'buongiorno', 'salve', 'benvenuti', 'gruppo', 'come', 'stai', 'bene',
        'qui', 'ora', 'adesso', 'tutto', 'tutti', 'questo', 'questa', 'anche', 'molto', 'puoi',
        'fare', 'clicca', 'avanti', 'indietro', 'impostazioni', 'portafoglio', 'premio', 'sì', 'ma',
      ]),
      trigrams: ['che', 'ion', 'per', 'ent', 'ato', 'tta', 'con', 'del', 'ell', 'lla', 'gli', 'zio', 'are', 'ere', 'ire', 'non', 'sta', 'ono', 'tti', 'ale'],
      diacritics: /[àèéìíîòóùú]/i,
      uniqueChars: /[ìòù]/i,
    },
    pl: {
      words: new Set([
        'nie', 'się', 'jest', 'jak', 'ale', 'czy', 'dla', 'tak', 'cześć', 'dziękuję', 'proszę',
        'witamy', 'grupa', 'tutaj', 'teraz', 'można', 'bardzo', 'dobrze', 'wszystko', 'gdzie',
        'kiedy', 'dlaczego', 'co', 'kto', 'kliknij', 'portfel', 'nagroda', 'ustawienia', 'dalej',
        'wstecz', 'dołącz', 'pomoc', 'mam', 'masz', 'mamy', 'będzie', 'przez', 'tego', 'jako',
      ]),
      trigrams: ['nie', 'prz', 'rze', 'sze', 'dzi', 'zie', 'jest', 'czy', 'ani', 'eni', 'owa', 'kie', 'jak', 'ści', 'ych', 'ego', 'pro', 'sta', 'wać', 'nym'],
      diacritics: /[ąćęłńóśźżĄĆĘŁŃÓŚŹŻ]/,
      uniqueChars: /[ąćęłńśźżĄĆĘŁŃŚŹŻ]/,
    },
  };

  // Common short English/chat loanwords often typed standalone inside Vietnamese groups
  const VN_CHAT_SHORT_LOANWORDS = new Set([
    'ok', 'okay', 'oke', 'okie', 'okela', 'check', 'done', 'fix', 'admin', 'ad', 'bro', 'boss',
    'link', 'bot', 'test', 'nice', 'good', 'thanks', 'tks', 'tk', 'ty', 'thx', 'hi', 'hello',
    'bye', 'gm', 'gn', 'lol', 'haha', 'hehe', 'hihi', 'wow', 'yes', 'no', 'go', 'next', 'back',
    'start', 'stop', 'wait', 'copy', 'paste', 'share', 'like', 'sub', 'vip', 'pro', 'free',
    'full', 'new', 'hot', 'top', 'all', 'auto', 'ping', 'lag', 'bug', 'log', 'key', 'code',
    'app', 'web', 'file', 'zip', 'pdf', 'vid', 'pic', 'img', 'acc', 'pass', 'mail', 'spam',
    'ban', 'kick', 'mute', 'pin', 'save', 'send', 'sent', 'ready', 'up', 'down', 'in', 'out',
    'on', 'off', 'join', 'claim', 'swap', 'mint', 'hold', 'buy', 'sell', 'fomo', 'fud', 'lfg',
    'gg', 'ez', 'rip', 'omg', 'wtf', 'brb', 'afk', 'dm', 'pm', 'rep', 'info', 'help', 'menu',
  ]);

  const TECH_CRYPTO_RE =
    /\b(airdrop|wallet|staking|stake|unstake|swap|gas|rpc|tx|txid|hash|token|coin|usdt|usdc|btc|eth|sol|ton|bnb|whitelist|wl|kyc|bot|api|sdk|claim|snapshot|mainnet|testnet|faucet|bridge|dex|cex|defi|nft|mint|presale|ido|ieo|pnl|roi|apy|apr|lp|tvl|seed|mnemonic|ledger|metamask|phantom|okx|binance|bybit|bitget|mexc|node|validator|farm|farming|retroactive|quest|referral|ref|invite|verify|captcha|trade|trading|long|short|leverage|margin|stop\s*loss|tp|sl|dev|deploy|github|docker|linux|script|proxy|vps)\b|空投|合约|撸毛|上车|钱包|搬砖|交易所|质押|挖矿|代币|节点|白名单|快照|主网|测试网|空頭|錢包|質押|合約|代幣|кошелек|дроп|аирдроп|токен|биржа|стейкинг|свап|блокчейн|газ|нода|вайтлист/iu;

  const FORMAL_NEWS_RE =
    /\b(announcement|official|schedule|maintenance|update|notice|press\s*release|statement|policy|terms|regulation|compliance|quarterly|report|released|effective\s*immediately|dear\s*users|attention)\b|公告|官方|通知|维护|声明|关于|暂停服务|恢复正常|正式上线|официально|объявление|уважаемые\s*пользователи|технические\s*работы|обновление/iu;

  function detectDomainHint(text) {
    if (!text) return { domain: 'natural', score: 0 };
    const cryptoMatches = text.match(new RegExp(TECH_CRYPTO_RE.source, 'giu')) || [];
    const formalMatches = text.match(new RegExp(FORMAL_NEWS_RE.source, 'giu')) || [];

    if (cryptoMatches.length >= 1 && cryptoMatches.length >= formalMatches.length) {
      return { domain: 'tech_crypto', score: cryptoMatches.length };
    }
    if (formalMatches.length >= 1) {
      return { domain: 'formal', score: formalMatches.length };
    }
    return { domain: 'natural', score: 0 };
  }

  function stripNonLanguageTokens(text) {
    return (text || '')
      .replace(/\[\[\s*T\s*\d+\s*\]\]/gi, ' ')
      .replace(/<\/?e\d+>/gi, ' ')
      .replace(/https?:\/\/\S+/gi, ' ')
      .replace(/\bt\.me\/\S+/gi, ' ')
      .replace(/\b0x[a-fA-F0-9]{10,}\b/g, ' ')
      .replace(/(?:^|\s)[@/#][A-Za-z0-9_]{2,}/g, ' ')
      .replace(/[0-9]+(?:[.,:/-][0-9]+)*/g, ' ')
      .trim();
  }

  function countScripts(str) {
    let latin = 0;
    let han = 0;
    let hiragana = 0;
    let katakana = 0;
    let hangul = 0;
    let cyrillic = 0;
    let arabic = 0;
    let thai = 0;
    let devanagari = 0;

    for (let i = 0; i < str.length; i++) {
      const cp = str.codePointAt(i);
      if (cp > 0xffff) i++;

      if ((cp >= 0x0041 && cp <= 0x005a) || (cp >= 0x0061 && cp <= 0x007a) || (cp >= 0x00c0 && cp <= 0x024f) || (cp >= 0x1e00 && cp <= 0x1eff)) {
        latin++;
      } else if ((cp >= 0x4e00 && cp <= 0x9fff) || (cp >= 0x3400 && cp <= 0x4dbf)) {
        han++;
      } else if (cp >= 0x3040 && cp <= 0x309f) {
        hiragana++;
      } else if (cp >= 0x30a0 && cp <= 0x30ff) {
        katakana++;
      } else if ((cp >= 0xac00 && cp <= 0xd7af) || (cp >= 0x1100 && cp <= 0x11ff) || (cp >= 0x3130 && cp <= 0x318f)) {
        hangul++;
      } else if (cp >= 0x0400 && cp <= 0x04ff) {
        cyrillic++;
      } else if (cp >= 0x0600 && cp <= 0x06ff) {
        arabic++;
      } else if (cp >= 0x0e00 && cp <= 0x0e7f) {
        thai++;
      } else if (cp >= 0x0900 && cp <= 0x097f) {
        devanagari++;
      }
    }

    const totalLetters = latin + han + hiragana + katakana + hangul + cyrillic + arabic + thai + devanagari;
    return { latin, han, hiragana, katakana, hangul, cyrillic, arabic, thai, devanagari, totalLetters };
  }

  function discriminateChineseVariant(str) {
    let simp = 0;
    let trad = 0;
    for (let i = 0; i < str.length; i++) {
      const ch = str[i];
      if (ZH_SIMPLIFIED_CHARS.has(ch)) simp++;
      else if (ZH_TRADITIONAL_CHARS.has(ch)) trad++;
    }
    return { simp, trad };
  }

  function scoreUnaccentedVietnamese(words) {
    if (!words.length) return { score: 0, strictHits: 0, tierAHits: 0 };
    let strictHits = 0;
    let tierAHits = 0;
    for (const raw of words) {
      const w = raw.toLowerCase();
      if (VI_UNACCENTED_STRICT.has(w)) strictHits++;
      if (VI_UNACCENTED_TIER_A.has(w)) tierAHits++;
    }
    return {
      strictHits,
      tierAHits,
      ratio: tierAHits / words.length,
    };
  }

  function scoreLatinLanguages(cleanStr, words, chatProfile) {
    const scores = {};
    for (const code of Object.keys(LATIN_PROFILES)) {
      scores[code] = 0.01;
    }
    scores.vi = 0.01;

    const lower = cleanStr.toLowerCase();
    const wordLowers = words.map((w) => w.toLowerCase());

    // 1. Accented Vietnamese signal
    const hasUniqueVn = VN_UNIQUE_RE.test(cleanStr);
    const vnAccentedWords = words.filter((w) => VN_ALL_ACCENTED_RE.test(w)).length;

    if (hasUniqueVn) {
      const vnRatio = vnAccentedWords / Math.max(1, words.length);
      if (words.length <= 3 && vnAccentedWords >= 1) {
        scores.vi += 18;
      } else if (vnAccentedWords >= 2 && vnRatio >= 0.32) {
        scores.vi += 22 * Math.min(1.5, vnRatio * 2);
      } else if (vnAccentedWords >= 1) {
        scores.vi += 4;
      }
    } else if (vnAccentedWords >= 2) {
      // Check Vietnamese stop words when no unique đ/ă/ơ/ư appears
      const vnCommonHits = wordLowers.filter((w) =>
        ['của', 'không', 'được', 'những', 'này', 'trong', 'với', 'cho', 'tôi', 'bạn', 'mình', 'nhé', 'nha', 'vào', 'thì', 'mà', 'là', 'có', 'và', 'để'].includes(w)
      ).length;
      if (vnCommonHits >= 2) scores.vi += 14;
    }

    // 2. Unaccented Vietnamese detection (guarded tightly against EN/ID/ES/FR)
    const unacc = scoreUnaccentedVietnamese(wordLowers);

    // 3. Score each Latin profile (stopwords + trigrams + unique diacritics)
    const padded = ' ' + wordLowers.join(' ') + ' ';
    for (const [code, prof] of Object.entries(LATIN_PROFILES)) {
      let s = 0;
      for (const w of wordLowers) {
        if (prof.words.has(w)) s += w.length <= 2 ? 1.4 : 3.4;
      }
      for (const tri of prof.trigrams) {
        if (padded.includes(tri)) s += 0.85;
      }
      if (prof.uniqueChars) {
        const uMatches = cleanStr.match(new RegExp(prof.uniqueChars.source, prof.uniqueChars.flags.includes('g') ? prof.uniqueChars.flags : prof.uniqueChars.flags + 'g')) || [];
        s += uMatches.length * 4.5;
      } else if (prof.diacritics) {
        const dMatches = cleanStr.match(new RegExp(prof.diacritics.source, 'gi')) || [];
        s += dMatches.length * 1.6;
      }
      scores[code] += s;
    }

    // Evaluate unaccented Vietnamese boost ONLY if non-VN Latin stopword evidence isn't dominant
    const topNonVn = Math.max(scores.en, scores.id, scores.es, scores.fr, scores.de, scores.pt, scores.tr, scores.it, scores.pl);
    if (!hasUniqueVn && vnAccentedWords === 0) {
      const enStopHits = wordLowers.filter((w) =>
        ['the', 'is', 'are', 'was', 'were', 'have', 'has', 'this', 'that', 'with', 'your', 'from', 'for', 'and', 'you', 'how', 'what', 'can', 'will', 'please', 'click', 'claim'].includes(w)
      ).length;
      const idStopHits = wordLowers.filter((w) =>
        ['yang', 'dan', 'tidak', 'untuk', 'dengan', 'ini', 'itu', 'saya', 'kamu', 'kita', 'sudah', 'bisa', 'atau', 'ada'].includes(w)
      ).length;

      if (
        enStopHits === 0 &&
        idStopHits === 0 &&
        ((unacc.strictHits >= 2) ||
          (unacc.strictHits >= 1 && unacc.tierAHits >= 2 && words.length <= 10) ||
          (unacc.tierAHits >= 3 && unacc.ratio >= 0.45) ||
          (chatProfile?.dominantLang === 'vi' && unacc.strictHits >= 1 && words.length <= 6))
      ) {
        scores.vi += 14 + unacc.strictHits * 5 + unacc.tierAHits * 2.5;
      }
    }

    // Normalize scores -> probabilities
    let sum = 0;
    for (const v of Object.values(scores)) sum += v;
    const probs = {};
    for (const [k, v] of Object.entries(scores)) {
      probs[k] = v / (sum || 1);
    }

    const sorted = Object.entries(probs).sort((a, b) => b[1] - a[1]);
    const best = sorted[0];
    const second = sorted[1];
    const margin = best[1] - (second ? second[1] : 0);

    // Compute realistic confidence from margin & word count
    const rawConf = Math.min(0.98, Math.max(0.25, best[1] * 0.65 + margin * 1.15 + Math.min(0.18, words.length * 0.02)));
    return {
      lang: best[0],
      confidence: rawConf,
      probs,
      isUnaccentedVi: best[0] === 'vi' && !hasUniqueVn && vnAccentedWords === 0,
      topNonVnScore: topNonVn,
    };
  }

  function applyBayesianPrior(localProbs, localConfidence, chatProfile, scriptStats) {
    if (!chatProfile || !chatProfile.dominantLang || !chatProfile.weights) {
      return { probs: localProbs, adjusted: false };
    }

    // Prior strength alpha scales inversely with local confidence (strong for ambiguous/short inputs)
    const isAmbiguousCjk =
      scriptStats.han > 0 &&
      scriptStats.hiragana === 0 &&
      scriptStats.katakana === 0 &&
      ((localProbs['zh-CN'] > 0 && Math.abs((localProbs['zh-CN'] || 0) - (localProbs['zh-TW'] || 0)) < 0.25) ||
        (scriptStats.han <= 6 && chatProfile.dominantLang === 'ja'));

    let alpha = 0;
    if (localConfidence < 0.48) alpha = 0.75;
    else if (localConfidence < 0.65) alpha = 0.4;
    else if (isAmbiguousCjk && (chatProfile.dominantLang === 'ja' || chatProfile.dominantLang === 'zh-TW' || chatProfile.dominantLang === 'zh-CN')) {
      alpha = 0.85;
    }

    if (alpha <= 0) return { probs: localProbs, adjusted: false };

    const totalW = Object.values(chatProfile.weights).reduce((a, b) => a + b, 0) || 1;
    const fused = {};
    let sum = 0;

    const candidateKeys = new Set([...Object.keys(localProbs), ...Object.keys(chatProfile.weights)]);
    for (const k of candidateKeys) {
      const lik = localProbs[k] ?? 0.005;
      // Don't let a Latin prior override a purely Cyrillic/Han/Korean local script, except Han -> ja/zh-CN/zh-TW
      if (scriptStats.han > 0 && scriptStats.latin === 0 && !['zh-CN', 'zh-TW', 'ja'].includes(k)) continue;
      if (scriptStats.cyrillic > 0 && scriptStats.latin === 0 && !['ru', 'uk'].includes(k)) continue;
      if (scriptStats.hangul > 0 && scriptStats.latin === 0 && k !== 'ko') continue;

      const prior = Math.max(0.02, (chatProfile.weights[k] || 0) / totalW);
      const val = lik * Math.pow(prior, alpha);
      fused[k] = val;
      sum += val;
    }

    if (sum <= 0) return { probs: localProbs, adjusted: false };
    for (const k of Object.keys(fused)) fused[k] /= sum;
    return { probs: fused, adjusted: true };
  }

  function detectTextLanguage(text, options) {
    const opts = options || {};
    const clean = stripNonLanguageTokens(text);
    const domainInfo = detectDomainHint(text);

    if (!clean) {
      return {
        lang: 'auto',
        confidence: 0,
        probs: {},
        isMixed: false,
        languages: [],
        isVietnamese: false,
        isUnaccentedVi: false,
        domainHint: domainInfo.domain,
        scriptStats: { totalLetters: 0 },
      };
    }

    const stats = countScripts(clean);
    if (stats.totalLetters === 0) {
      return {
        lang: 'auto',
        confidence: 0,
        probs: {},
        isMixed: false,
        languages: [],
        isVietnamese: false,
        isUnaccentedVi: false,
        domainHint: domainInfo.domain,
        scriptStats: stats,
      };
    }

    const probs = {};
    const detectedSet = [];
    let primaryLang = 'auto';
    let confidence = 0.5;
    let isUnaccentedVi = false;

    const cjkTotal = stats.han + stats.hiragana + stats.katakana;
    const latinWords = (clean.match(/[A-Za-z\u00C0-\u024F\u1E00-\u1EFF]+/g) || []).filter((w) => w.length >= 2);

    // Check multi-script mixing (e.g., Chinese + English sentence, or Russian + English)
    const activeScripts = [];
    if (cjkTotal >= 2) activeScripts.push('cjk');
    if (stats.hangul >= 2) activeScripts.push('hangul');
    if (stats.cyrillic >= 2) activeScripts.push('cyrillic');
    if (stats.thai >= 2) activeScripts.push('thai');
    if (stats.arabic >= 2) activeScripts.push('arabic');
    if (stats.devanagari >= 2) activeScripts.push('devanagari');
    if (stats.latin >= 4 && latinWords.length >= 2) activeScripts.push('latin');

    const isMultiScriptMixed = activeScripts.length >= 2;

    // Dominant script decision
    if (stats.hiragana + stats.katakana >= 1 && stats.hiragana + stats.katakana + stats.han >= stats.latin) {
      primaryLang = 'ja';
      confidence = Math.min(0.99, 0.78 + (stats.hiragana + stats.katakana) * 0.05);
      probs.ja = confidence;
      probs['zh-CN'] = 1 - confidence;
      detectedSet.push('ja');
    } else if (stats.hangul >= 1 && stats.hangul >= stats.han && stats.hangul >= stats.latin) {
      primaryLang = 'ko';
      confidence = Math.min(0.99, 0.85 + stats.hangul * 0.03);
      probs.ko = confidence;
      detectedSet.push('ko');
    } else if (stats.han >= 1 && stats.han >= stats.latin * 0.45) {
      const zhVar = discriminateChineseVariant(clean);
      if (zhVar.trad > zhVar.simp) {
        primaryLang = 'zh-TW';
        confidence = Math.min(0.98, 0.75 + (zhVar.trad - zhVar.simp) * 0.06);
        probs['zh-TW'] = confidence;
        probs['zh-CN'] = 0.15 * (1 - confidence);
        if (stats.han <= 6) probs.ja = 0.08;
      } else if (zhVar.simp > zhVar.trad) {
        primaryLang = 'zh-CN';
        confidence = Math.min(0.98, 0.75 + (zhVar.simp - zhVar.trad) * 0.06);
        probs['zh-CN'] = confidence;
        probs['zh-TW'] = 0.15 * (1 - confidence);
        if (stats.han <= 6) probs.ja = 0.08;
      } else {
        // Pure Kanji/Hanzi with no simplified/traditional marker (e.g., "了解", "設定", "開始")
        primaryLang = 'zh-CN';
        confidence = 0.56;
        probs['zh-CN'] = 0.46;
        probs['zh-TW'] = 0.30;
        probs.ja = 0.24;
      }
      detectedSet.push(primaryLang);
    } else if (stats.cyrillic >= 1 && stats.cyrillic >= stats.latin * 0.5) {
      const ukHits = (clean.match(UK_ONLY_RE) || []).length;
      const ruHits = (clean.match(RU_ONLY_RE) || []).length;
      if (ukHits > ruHits) {
        primaryLang = 'uk';
        confidence = Math.min(0.99, 0.8 + ukHits * 0.06);
        probs.uk = confidence;
        probs.ru = 1 - confidence;
      } else {
        primaryLang = 'ru';
        confidence = ruHits > 0 ? Math.min(0.99, 0.82 + ruHits * 0.05) : 0.76;
        probs.ru = confidence;
        probs.uk = 1 - confidence;
      }
      detectedSet.push(primaryLang);
    } else if (stats.thai >= 2 && stats.thai >= stats.latin) {
      primaryLang = 'th';
      confidence = 0.96;
      probs.th = 0.96;
      detectedSet.push('th');
    } else if (stats.arabic >= 2 && stats.arabic >= stats.latin) {
      primaryLang = 'ar';
      confidence = 0.96;
      probs.ar = 0.96;
      detectedSet.push('ar');
    } else if (stats.devanagari >= 2 && stats.devanagari >= stats.latin) {
      primaryLang = 'hi';
      confidence = 0.96;
      probs.hi = 0.96;
      detectedSet.push('hi');
    } else if (stats.latin > 0) {
      const latRes = scoreLatinLanguages(clean, latinWords.length ? latinWords : clean.split(/\s+/).filter(Boolean), opts.chatProfile);
      primaryLang = latRes.lang;
      confidence = latRes.confidence;
      isUnaccentedVi = latRes.isUnaccentedVi;
      Object.assign(probs, latRes.probs);
      detectedSet.push(primaryLang);
    }

    // Track secondary language for multi-script code-switching (e.g., "兄弟们 check this airdrop")
    let latinMixedSub = null;
    if (isMultiScriptMixed && stats.latin >= 4 && !['en', 'vi', 'id', 'es', 'fr', 'de', 'pt', 'tr', 'it', 'pl'].includes(primaryLang)) {
      const latRes = scoreLatinLanguages(clean, latinWords, opts.chatProfile);
      latinMixedSub = latRes.lang;
      if (!detectedSet.includes(latinMixedSub)) detectedSet.push(latinMixedSub);
    } else if (isMultiScriptMixed && cjkTotal >= 2 && !['zh-CN', 'zh-TW', 'ja'].includes(primaryLang)) {
      detectedSet.push(stats.hiragana + stats.katakana > 0 ? 'ja' : 'zh-CN');
    }

    // Apply Bayesian fusion with per-chat prior when local evidence is ambiguous
    const bayes = applyBayesianPrior(probs, confidence, opts.chatProfile, stats);
    if (bayes.adjusted) {
      const sorted = Object.entries(bayes.probs).sort((a, b) => b[1] - a[1]);
      if (sorted[0]) {
        primaryLang = sorted[0][0];
        confidence = Math.max(confidence, Math.min(0.92, sorted[0][1] + 0.15));
        Object.assign(probs, bayes.probs);
        if (detectedSet.length) detectedSet[0] = primaryLang;
      }
    }

    const isVietnamese = primaryLang === 'vi' && !isMultiScriptMixed;

    return {
      lang: primaryLang,
      confidence,
      probs,
      isMixed: isMultiScriptMixed,
      languages: detectedSet,
      isVietnamese,
      isUnaccentedVi,
      domainHint: domainInfo.domain,
      scriptStats: stats,
    };
  }

  function shouldSkipForChat(text, kind, chatProfile, options) {
    const opts = options || {};
    const clean = stripNonLanguageTokens(text);

    if (!clean || !/\p{L}/u.test(clean)) {
      return {
        skip: true,
        detection: {
          lang: 'auto',
          confidence: 0,
          probs: {},
          isMixed: false,
          languages: [],
          isVietnamese: false,
          isUnaccentedVi: false,
          domainHint: 'natural',
          scriptStats: { totalLetters: 0 },
        },
      };
    }

    const detection = detectTextLanguage(text, { chatProfile, kind });

    if (kind !== 'button') {
      const hasNonLatin =
        (detection.scriptStats.han || 0) +
          (detection.scriptStats.hiragana || 0) +
          (detection.scriptStats.katakana || 0) +
          (detection.scriptStats.hangul || 0) +
          (detection.scriptStats.cyrillic || 0) +
          (detection.scriptStats.thai || 0) +
          (detection.scriptStats.arabic || 0) +
          (detection.scriptStats.devanagari || 0) >
        0;
      const alphaWords = clean.match(/\p{L}{2,}/gu) || [];
      if (!hasNonLatin && alphaWords.length === 0) {
        return { skip: true, detection };
      }
    }

    // Pure Vietnamese -> skip
    if (detection.isVietnamese && !detection.isMixed) {
      return { skip: true, detection };
    }

    // Smart per-chat loanword skip: inside a Vietnamese group, short casual words like "ok", "check", "done", "bro" shouldn't waste translation calls
    if (
      opts.smartPerChatSkipVi !== false &&
      kind !== 'button' &&
      chatProfile &&
      chatProfile.dominantLang === 'vi' &&
      chatProfile.dominantConfidence >= 0.58
    ) {
      const words = clean.toLowerCase().split(/\s+/).filter(Boolean);
      if (words.length <= 2 && words.every((w) => VN_CHAT_SHORT_LOANWORDS.has(w.replace(/[^a-z]/g, '')))) {
        return { skip: true, detection };
      }
    }

    return { skip: false, detection };
  }

  function createChatLanguageProfiler(initialData) {
    const DECAY = 0.94;
    const profiles = new Map();

    function ensureProfile(chatId) {
      const id = chatId || 'default';
      let p = profiles.get(id);
      if (!p) {
        p = {
          chatId: id,
          chatTitle: '',
          seededTitle: '',
          weights: {},
          domainCounts: { natural: 0, tech_crypto: 0, formal: 0 },
          sampleCount: 0,
          dominantLang: 'auto',
          dominantConfidence: 0,
          secondaryLang: null,
          domainHint: 'natural',
          pronounMode: 'auto',
          muted: false,
          updatedAt: Date.now(),
        };
        profiles.set(id, p);
      }
      return p;
    }

    function recomputeSummary(p) {
      const entries = Object.entries(p.weights).filter(([, w]) => w > 0.02);
      if (entries.length === 0) {
        p.dominantLang = 'auto';
        p.dominantConfidence = 0;
        p.secondaryLang = null;
      } else {
        entries.sort((a, b) => b[1] - a[1]);
        const total = entries.reduce((sum, [, w]) => sum + w, 0) || 1;
        p.dominantLang = entries[0][0];
        p.dominantConfidence = entries[0][1] / total;
        if (entries[1] && entries[1][1] / total >= 0.22 && entries[1][0] !== p.dominantLang) {
          p.secondaryLang = entries[1][0];
        } else {
          p.secondaryLang = null;
        }
      }

      const d = p.domainCounts || { natural: 0, tech_crypto: 0, formal: 0 };
      if ((d.tech_crypto || 0) >= 2 && d.tech_crypto >= (d.formal || 0)) {
        p.domainHint = 'tech_crypto';
      } else if ((d.formal || 0) >= 2) {
        p.domainHint = 'formal';
      } else {
        p.domainHint = 'natural';
      }
      p.updatedAt = Date.now();
    }

    function seedTitle(chatId, chatTitle) {
      if (!chatId || !chatTitle) return;
      const p = ensureProfile(chatId);
      const trimmed = chatTitle.trim();
      p.chatTitle = trimmed;
      if (!trimmed || p.seededTitle === trimmed) return;
      p.seededTitle = trimmed;

      const det = detectTextLanguage(trimmed, { kind: 'title' });
      if (det.lang && det.lang !== 'auto' && det.confidence >= 0.65) {
        p.weights[det.lang] = (p.weights[det.lang] || 0) + 0.65;
      }
      if (det.domainHint && det.domainHint !== 'natural') {
        p.domainCounts[det.domainHint] = (p.domainCounts[det.domainHint] || 0) + 1;
      }
      recomputeSummary(p);
    }

    function observe(chatId, text, detection, weightMultiplier = 1) {
      if (!chatId) return null;
      const p = ensureProfile(chatId);
      const det = detection || detectTextLanguage(text, { chatProfile: p });
      if (!det || !det.lang || det.lang === 'auto' || det.confidence < 0.25) {
        return getProfile(chatId);
      }

      // Exponential decay keeps recent messages responsive if a group changes language
      for (const k of Object.keys(p.weights)) {
        p.weights[k] *= DECAY;
        if (p.weights[k] < 0.005) delete p.weights[k];
      }

      const lenFactor = Math.min(2.4, Math.max(0.45, Math.sqrt((text || '').length / 18)));
      const baseWeight = lenFactor * det.confidence * weightMultiplier;

      if (det.probs && Object.keys(det.probs).length > 0) {
        for (const [langCode, prob] of Object.entries(det.probs)) {
          if (prob >= 0.08) {
            p.weights[langCode] = (p.weights[langCode] || 0) + baseWeight * prob;
          }
        }
      } else {
        p.weights[det.lang] = (p.weights[det.lang] || 0) + baseWeight;
      }

      // For mixed scripts, also give partial credit to secondary detected languages
      if (det.isMixed && Array.isArray(det.languages)) {
        for (const extraLang of det.languages.slice(1)) {
          p.weights[extraLang] = (p.weights[extraLang] || 0) + baseWeight * 0.38;
        }
      }

      if (det.domainHint) {
        p.domainCounts[det.domainHint] = (p.domainCounts[det.domainHint] || 0) + 1;
      }
      p.sampleCount++;
      recomputeSummary(p);
      return getProfile(chatId);
    }

    function recordFeedback(chatId, verifiedLang, weight = 1.2) {
      const norm = normalizeLangCode(verifiedLang);
      if (!chatId || !norm || norm === 'auto') return null;
      const p = ensureProfile(chatId);
      for (const k of Object.keys(p.weights)) {
        p.weights[k] *= 0.96;
      }
      p.weights[norm] = (p.weights[norm] || 0) + weight;
      recomputeSummary(p);
      return getProfile(chatId);
    }

    function getProfile(chatId) {
      const p = profiles.get(chatId || 'default');
      if (!p) {
        return {
          chatId: chatId || 'default',
          chatTitle: '',
          weights: {},
          sampleCount: 0,
          dominantLang: 'auto',
          dominantConfidence: 0,
          secondaryLang: null,
          domainHint: 'natural',
          pronounMode: 'auto',
          muted: false,
        };
      }
      return {
        chatId: p.chatId,
        chatTitle: p.chatTitle,
        weights: { ...p.weights },
        sampleCount: p.sampleCount,
        dominantLang: p.dominantLang,
        dominantConfidence: p.dominantConfidence,
        secondaryLang: p.secondaryLang,
        domainHint: p.domainHint,
        pronounMode: p.pronounMode || 'auto',
        muted: p.muted,
        updatedAt: p.updatedAt,
      };
    }

    function setPronounMode(chatId, mode) {
      const p = ensureProfile(chatId);
      p.pronounMode = mode || 'auto';
      p.updatedAt = Date.now();
      return p.pronounMode;
    }

    function getPronounMode(chatId) {
      const p = profiles.get(chatId || 'default');
      return (p && p.pronounMode) || 'auto';
    }

    function setMuted(chatId, muted) {
      const p = ensureProfile(chatId);
      p.muted = Boolean(muted);
      p.updatedAt = Date.now();
      return p.muted;
    }

    function isMuted(chatId) {
      const p = profiles.get(chatId || 'default');
      return Boolean(p && p.muted);
    }

    function resolveOutgoingLang(chatId, fallbackLang = 'English') {
      const p = profiles.get(chatId || 'default');
      let targetCode = 'auto';
      if (p) {
        if (p.dominantLang && p.dominantLang !== 'auto' && p.dominantLang !== 'vi') {
          targetCode = p.dominantLang;
        } else if (p.dominantLang === 'vi' && p.secondaryLang && p.secondaryLang !== 'vi') {
          targetCode = p.secondaryLang;
        }
      }
      if (targetCode === 'auto') {
        targetCode = normalizeLangCode(fallbackLang);
        if (targetCode === 'auto' || targetCode === 'vi') targetCode = 'en';
      }
      return { ...getLangMeta(targetCode), isAuto: true };
    }

    function exportState(maxEntries = 200) {
      const list = Array.from(profiles.values())
        .sort((a, b) => (b.updatedAt || 0) - (a.updatedAt || 0))
        .slice(0, maxEntries);
      return list;
    }

    function importState(list) {
      if (!Array.isArray(list)) return;
      for (const item of list) {
        if (!item || !item.chatId) continue;
        profiles.set(item.chatId, {
          chatId: item.chatId,
          chatTitle: item.chatTitle || '',
          seededTitle: item.seededTitle || '',
          weights: { ...(item.weights || {}) },
          domainCounts: { natural: 0, tech_crypto: 0, formal: 0, ...(item.domainCounts || {}) },
          sampleCount: item.sampleCount || 0,
          dominantLang: item.dominantLang || 'auto',
          dominantConfidence: item.dominantConfidence || 0,
          secondaryLang: item.secondaryLang || null,
          domainHint: item.domainHint || 'natural',
          pronounMode: item.pronounMode || 'auto',
          muted: Boolean(item.muted),
          updatedAt: item.updatedAt || Date.now(),
        });
      }
    }

    function clear() {
      profiles.clear();
    }

    function size() {
      return profiles.size;
    }

    if (initialData) importState(initialData);

    return {
      seedTitle,
      observe,
      recordFeedback,
      getProfile,
      setPronounMode,
      getPronounMode,
      setMuted,
      isMuted,
      resolveOutgoingLang,
      exportState,
      importState,
      clear,
      size,
    };
  }

  const api = {
    LANG_META,
    normalizeLangCode,
    getLangMeta,
    detectDomainHint,
    detectTextLanguage,
    shouldSkipForChat,
    createChatLanguageProfiler,
  };

  if (typeof module !== 'undefined' && module.exports) {
    module.exports = api;
  } else {
    globalScope.TgViLangDetector = api;
  }
})(typeof self !== 'undefined' ? self : globalThis);
