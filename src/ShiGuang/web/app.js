(() => {
  'use strict';

  const $ = (id) => document.getElementById(id);
  const params = new URLSearchParams(location.search);
  const MOCK = params.has('mock');
  const MOCK_ART = params.has('art');
  const bridge = window.chrome && window.chrome.webview;
  const audio = $('audio');

  const state = {
    version: '1.1.0',
    settings: {
      speedMode: 'standard',
      performanceMode: false,
      volume: 0.85,
      theme: 'dark',
      palette: -1,
      customAccent: false,
      accentA: '#f4b39c',
      accentB: '#b9a6ea',
      accentStrength: 1,
      coverMode: 'auto',
      lyricsScale: 1,
      backgroundMotion: true,
      visualizerEnabled: true,
      autoPrecache: false,
      loopMode: 'list',
      language: 'zh',
      richMotion: false,
      seekLyricsPreview: false
    },
    language: 'zh',
    oobeCompleted: true,
    oobeVisible: false,
    oobeStep: 0,
    oobePerf: true,
    oobeAutoplay: true,
    forceOobe: params.has('oobe'),
    autoplay: false,
    drives: [],
    activeDrive: null,
    disc: null,
    mediaId: '',
    discPalette: 0,
    queue: [],
    index: -1,
    playing: false,
    fullscreen: false,
    lrcLines: [],
    lrcIndex: -1,
    pendingAutoPlay: MOCK ? false : params.has('drive'),
    pendingSeek: null,
    pendingSeekTo: null,
    cachePhase: 'none',
    drawerOpen: false,
    toastTimer: null,
    toastAction: 'play',
    pollTimer: null,
    coverToken: 0,
    mockTime: 0,
    mockTimer: 0
  };

  /* ---------------- 工具 ---------------- */

  const pad = (n) => String(n).padStart(2, '0');
  const fmt = (sec) => {
    if (!isFinite(sec) || sec < 0) sec = 0;
    const m = Math.floor(sec / 60);
    const s = Math.floor(sec % 60);
    return `${m}:${pad(s)}`;
  };
  const fmtLong = (sec) => {
    if (!isFinite(sec) || sec <= 0) return t('fmt.zero');
    const m = Math.round(sec / 60);
    return m >= 60
      ? t('fmt.hours', { h: Math.floor(m / 60), m: m % 60 })
      : t('fmt.minutes', { m });
  };
  const b64url = (text) => {
    const bytes = new TextEncoder().encode(text);
    let bin = '';
    for (let i = 0; i < bytes.length; i++) bin += String.fromCharCode(bytes[i]);
    return btoa(bin).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
  };
  const post = (path, body) => fetch(path, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body || {})
  }).then(async (res) => {
    const data = await res.json().catch(() => ({}));
    if (!res.ok) throw new Error(data.error || data.message || `HTTP ${res.status}`);
    return data;
  });
  const get = (path) => fetch(path, { cache: 'no-store' }).then(async (res) => {
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    return res.json();
  });

  /* ---------------- 多语言 ---------------- */

  const I18N = {
    zh: {
      'brand.name': '碟漾',
      'drive.none': '未检测到光驱',
      'drive.ready': '已就绪',
      'drive.emptyLabel': '空',
      'kind.audioCd': '音频 CD',
      'kind.data': '数据光盘',
      'kind.dvd': 'DVD 视频',
      'kind.ready': '已就绪',
      'tools.queue': '曲目',
      'tools.queueTitle': '显示曲目',
      'tools.fullscreen': '全屏',
      'tools.fullscreenTitle': '全屏（F11）',
      'tools.settings': '设置',
      'win.minimize': '最小化',
      'win.maximize': '最大化',
      'win.close': '关闭',
      'common.prev': '上一首',
      'common.play': '播放',
      'common.next': '下一首',
      'common.volume': '音量',
      'common.open': '打开',
      'common.back': '返回',
      'fullscreen.exit': '退出全屏',
      'empty.title': '把一张光盘放进来',
      'empty.desc': '碟漾会自动识别 CD 或 DVD，并在这里开始播放。',
      'empty.autoplay': '启用插入自动播放',
      'empty.rescan': '刷新光驱',
      'disc.defaultTitle': '未命名光碟',
      'disc.reading': '正在读取光盘信息…',
      'disc.untitledCd': '未命名的音频 CD',
      'disc.untitled': '未命名的光盘',
      'disc.subCd': '{n} 首曲目 · {duration}',
      'disc.subFiles': '{n} 个音频文件',
      'disc.labelCd': 'AUDIO CD',
      'disc.labelDisc': 'COMPACT DISC',
      'disc.queueTracks': '音轨列表',
      'disc.queueFiles': '音频文件',
      'chip.standard': '标准速度',
      'chip.low': '低速静音',
      'chip.preload': '预存模式',
      'chip.cached': '已预存 · 光驱静音',
      'chip.trackCountCd': '{n} 首 · {duration}',
      'chip.trackCountFiles': '{n} 个文件',
      'lyrics.idle': '纯音乐 · 静待歌词',
      'lyrics.idleHint': '把同名 .lrc 文件放在音频旁，即可在这里滚动显示',
      'mini.idle': '未在播放',
      'mini.notPlaying': '未在播放',
      'bar.queueTitle': '曲目列表',
      'queue.eyebrow': '曲目',
      'queue.title': '曲目列表',
      'queue.close': '关闭曲目',
      'queue.trackLabel': '音轨 {n}',
      'queue.trackSub': 'CD-DA · 44.1 kHz',
      'queue.count': '共 {n} 首 · {duration}',
      'queue.empty': '没有可播放的音轨',
      'queue.lossless': 'CD-DA · 无损直通',
      'queue.local': '本地音频',
      'mode.standard': '标准',
      'mode.low': '低速静音',
      'mode.preload': '预存',
      'mode.standard.name': '标准',
      'mode.standard.desc': '按设备标准速度读取，即插即听，最省心。',
      'mode.standard.short': '即插即听，最省心',
      'mode.low.name': '低速静音',
      'mode.low.desc': '使用光驱允许的最低转速；读取跟不上时会自动适度提速。',
      'mode.low.short': '最低转速，最安静',
      'mode.preload.name': '预存',
      'mode.preload.desc': '先把光盘音频缓存到本地，之后光驱完全停转，最安静。',
      'mode.preload.short': '先缓存到本地，光驱停转',
      'mode.tip': '选择后立即生效，可在播放中随时切换。',
      'sheet.eyebrow': '光驱',
      'sheet.title': '读取模式',
      'preload.building': '预存 {percent}%',
      'preload.note': '正在预存 {current}/{total} · {percent}%',
      'preload.failedNote': '预存失败，请查看诊断日志',
      'settings.title': '设置',
      'nav.appearance': '外观',
      'nav.playback': '播放',
      'nav.performance': '性能',
      'nav.drive': '光驱与缓存',
      'nav.system': '系统',
      'nav.about': '关于',
      'appearance.title': '外观',
      'theme.name': '界面主题',
      'theme.desc': '深色适合夜间聆听，浅色在明亮环境下更通透',
      'theme.dark': '深色',
      'theme.light': '浅色',
      'palette.name': '配色方案',
      'palette.desc': '决定背景光晕、黑胶标签与界面强调色',
      'palette.auto': '自动',
      'palette.autoTitle': '跟随光盘',
      'palette.aurora': '极光',
      'palette.rose': '玫瑰',
      'palette.amber': '琥珀',
      'palette.celadon': '青瓷',
      'palette.dusk': '暮紫',
      'accent.name': '自定义调色',
      'accent.desc': '用两种颜色生成专属渐变，并调节浓度',
      'accent.colorName': '渐变颜色',
      'accent.colorDesc': '输入 16 进制色值，例如 #F4B39C，也可直接取色',
      'accent.startAria': '渐变起始色',
      'accent.startHexAria': '起始色十六进制',
      'accent.endAria': '渐变结束色',
      'accent.endHexAria': '结束色十六进制',
      'accent.strength': '浓度',
      'cover.name': '封面显示',
      'cover.desc': '有封面时，黑胶唱片整体显示为圆形封面',
      'cover.auto': '自动',
      'cover.cover': '始终封面',
      'cover.vinyl': '始终黑胶',
      'lyrics.name': '歌词字号',
      'lyrics.desc': '调整播放页歌词的显示大小',
      'lyrics.small': '小',
      'lyrics.normal': '标准',
      'lyrics.large': '大',
      'motion.name': '动态背景',
      'motion.desc': '极光光晕随时间缓慢流动，关闭后更省电',
      'playback.title': '播放',
      'playback.speed.name': '默认读取模式',
      'playback.speed.desc': '每次插入光盘后使用的光驱策略',
      'playback.speed.low': '低速',
      'playback.precache.name': '插入时自动预存',
      'playback.precache.desc': '插入光盘后立刻把音频缓存到本地，稍后播放更安静',
      'playback.loop.name': '播放结束',
      'playback.loop.desc': '一首结束后继续播放还是停止',
      'playback.loop.off': '停止',
      'playback.loop.list': '列表循环',
      'playback.loop.one': '单曲循环',
      'playback.volume.name': '音量',
      'playback.volume.desc': '与播放条上的音量保持同步',
      'perf.title': '性能与动效',
      'perf.low.name': '低性能模式',
      'perf.low.desc': '关闭模糊、光晕与全部动画，适合老设备',
      'perf.viz.name': '频谱动画',
      'perf.viz.desc': '播放时在歌词下方显示实时频谱',
      'perf.seek.name': '进度条拖动优化(实验性)',
      'perf.seek.desc': '拖动进度条时，歌词会实时切换到当前所在的部分',
      'perf.rich.name': '更好的动画效果(实验性)',
      'perf.rich.desc': '增加更多华丽的过渡动画与细节效果，让体验更加丝滑',
      'drive.title': '光驱与缓存',
      'drive.current': '当前光盘',
      'drive.none': '未插入光盘',
      'drive.eject': '弹出',
      'drive.cache': '本地缓存',
      'drive.clear': '清空',
      'system.title': '系统与诊断',
      'system.lang.name': '界面语言',
      'system.lang.desc': '切换后立即生效，可在中文与英文之间选择',
      'system.lang.zh': '中文',
      'system.lang.en': 'English',
      'system.autoplay.name': '插入光盘时自动唤起',
      'system.autoplay.desc': '注册到 Windows 自动播放，覆盖音频 CD、DVD 音频与数据光盘',
      'system.reregister.name': '重新注册自动播放',
      'system.reregister.desc': '移动过程序位置或控制面板里找不到碟漾时，点这里修复',
      'system.reregister.btn': '重新注册',
      'system.logs.name': '诊断日志',
      'system.logs.desc': '遇到问题时，把日志文件发给开发者即可定位',
      'about.name': '碟漾 · DiscRipple',
      'about.version': '版本 {v}',
      'about.desc': '为 PC 光驱聆听而作的本地音乐播放器。所有音频、封面与歌词均在本机读取，不上传任何数据。',
      'about.author': '原作者 GitHub',
      'about.github': '打开主页',
      'about.feedback': '问题反馈',
      'about.feedbackDesc': '发布前建议附上诊断日志，方便快速定位',
      'about.logs': '打开日志',
      'about.foot': '© 2026 碟漾 DiscRipple',
      'about.thanks': '感谢每一位仍然收藏光盘的人',
      'about.oss.title': '使用的开源项目',
      'about.oss.desc': '本应用基于以下开源或免费分发的项目构建，感谢它们的作者。',
      'about.oss.webviewNote': 'SDK 为 BSD-3-Clause；WebView2 运行时由 Microsoft 提供并受其条款约束',
      'about.oss.frontend': '前端原生实现',
      'about.oss.frontendDesc': 'HTML / CSS / JavaScript，无第三方前端库',
      'fmt.zero': '0 分钟',
      'fmt.hours': '{h} 小时 {m} 分钟',
      'fmt.minutes': '{m} 分钟',
      'toast.audioCd': '检测到音频 CD',
      'toast.dvd': '检测到 DVD 视频光盘',
      'toast.data': '检测到数据光盘',
      'toast.audioFiles': '{n} 个音频文件',
      'toast.selectTracks': '选择曲目',
      'toast.preloadDone': '预存完成',
      'toast.preloadDoneSub': '已切换到本地缓存，光驱可以安静下来了',
      'toast.preloadFail': '预存失败',
      'toast.playFail': '无法开始播放',
      'toast.playFailSub': '请确认光盘仍在光驱中，详情已写入诊断日志',
      'toast.logs': '查看日志',
      'toast.playing': '正在播放',
      'toast.audioFail': '音轨读取失败',
      'toast.audioFailSub': '详情已写入诊断日志，可点右侧打开查看',
      'toast.cacheCleared': '缓存已清空',
      'toast.cacheClearedSub': '本地已释放空间',
      'toast.autoplayOn': '自动播放已开启',
      'toast.autoplayOff': '自动播放已关闭',
      'toast.settingFail': '设置失败',
      'toast.modeFail': '模式切换失败',
      'toast.mode': '读取模式',
      'toast.registerOk': '自动播放已重新注册',
      'toast.registerFail': '注册失败',
      'toast.registerHint': '插入光盘时会自动打开碟漾',
      'toast.demo': '演示模式',
      'toast.demoAutoplay': '打包运行后会自动注册',
      'toast.demoLogs': '打包运行后可打开日志目录',
      'toast.demoEject': '无真实光驱可弹出',
      'toast.ejectOk': '光盘已弹出',
      'toast.ejectFail': '弹出失败',
      'toast.openFail': '打开失败',
      'toast.logsOpened': '已打开日志目录',
      'toast.github': '原作者 GitHub',
      'toast.precacheOn': '已开启自动预存',
      'toast.precacheOff': '已关闭自动预存',
      'toast.precacheHint': '下次插入光盘时生效',
      'oobe.welcome.eyebrow': '欢迎',
      'oobe.welcome.title': '碟漾 DiscRipple',
      'oobe.welcome.sub': '让旧光盘在新屏幕上重新泛起涟漪。',
      'oobe.welcome.desc': '只需几步完成初始设置，之后随时可以在设置里修改。',
      'oobe.language.eyebrow': '语言',
      'oobe.language.title': '选择界面语言',
      'oobe.language.desc': '之后可以在「设置 › 系统与诊断」中随时切换。',
      'oobe.style.eyebrow': '风格',
      'oobe.style.title': '挑选你的风格',
      'oobe.style.desc': '现在就可以预览主题与配色，随后还能自定义渐变。',
      'oobe.autoplay.eyebrow': '自动播放',
      'oobe.autoplay.title': '插入光盘时自动播放',
      'oobe.autoplay.desc': '开启后，放入 CD 或 DVD 时 Windows 会自动唤起碟漾并开始播放。',
      'oobe.autoplay.on': '开启自动播放',
      'oobe.autoplay.onDesc': '推荐，插入光盘即开始聆听',
      'oobe.autoplay.off': '暂不开启',
      'oobe.autoplay.offDesc': '需要时可在设置内开启',
      'oobe.speed.eyebrow': '读取模式',
      'oobe.speed.title': '默认读取模式',
      'oobe.speed.desc': '决定每次插入光盘后光驱的工作方式，播放中可以随时切换。',
      'oobe.perf.eyebrow': '高性能',
      'oobe.perf.title': '是否启用高性能功能',
      'oobe.perf.desc': '包含频谱、光影动效、更好的动画效果与进度条拖动优化。也可以选择轻量模式以节省资源。',
      'oobe.perf.on': '启用全部特性',
      'oobe.perf.onDesc': '频谱 · 光影 · 华丽动画 · 拖动歌词预览',
      'oobe.perf.off': '轻量模式',
      'oobe.perf.offDesc': '关闭动效，优先流畅与省电',
      'oobe.done.eyebrow': '完成',
      'oobe.done.title': '一切就绪',
      'oobe.done.desc': '把一张光盘放进来，碟漾会在光晕里重新唱起那些旧时光。',
      'oobe.done.hint': '所有设置都可以在「设置」中随时调整。',
      'oobe.back': '上一步',
      'oobe.next': '继续',
      'oobe.finish': '开始聆听',
      'oobe.step': '第 {n} 步，共 {m} 步'
    },
    en: {
      'brand.name': 'DiscRipple',
      'drive.none': 'No disc drive detected',
      'drive.ready': 'Ready',
      'drive.emptyLabel': 'empty',
      'kind.audioCd': 'Audio CD',
      'kind.data': 'Data disc',
      'kind.dvd': 'DVD video',
      'kind.ready': 'Ready',
      'tools.queue': 'Tracks',
      'tools.queueTitle': 'Show tracks',
      'tools.fullscreen': 'Fullscreen',
      'tools.fullscreenTitle': 'Fullscreen (F11)',
      'tools.settings': 'Settings',
      'win.minimize': 'Minimize',
      'win.maximize': 'Maximize',
      'win.close': 'Close',
      'common.prev': 'Previous',
      'common.play': 'Play',
      'common.next': 'Next',
      'common.volume': 'Volume',
      'common.open': 'Open',
      'common.back': 'Back',
      'fullscreen.exit': 'Exit fullscreen',
      'empty.title': 'Put a disc in',
      'empty.desc': 'DiscRipple detects CDs and DVDs automatically and starts playback here.',
      'empty.autoplay': 'Enable auto-play on insert',
      'empty.rescan': 'Refresh drives',
      'disc.defaultTitle': 'Untitled disc',
      'disc.reading': 'Reading disc…',
      'disc.untitledCd': 'Untitled audio CD',
      'disc.untitled': 'Untitled disc',
      'disc.subCd': '{n} tracks · {duration}',
      'disc.subFiles': '{n} audio files',
      'disc.labelCd': 'AUDIO CD',
      'disc.labelDisc': 'COMPACT DISC',
      'disc.queueTracks': 'Tracks',
      'disc.queueFiles': 'Audio files',
      'chip.standard': 'Standard speed',
      'chip.low': 'Quiet low speed',
      'chip.preload': 'Preload mode',
      'chip.cached': 'Preloaded · drive idle',
      'chip.trackCountCd': '{n} tracks · {duration}',
      'chip.trackCountFiles': '{n} files',
      'lyrics.idle': 'Instrumental · waiting for lyrics',
      'lyrics.idleHint': 'Place a matching .lrc file next to the audio to show scrolling lyrics here',
      'mini.idle': 'Nothing playing',
      'mini.notPlaying': 'Nothing playing',
      'bar.queueTitle': 'Track list',
      'queue.eyebrow': 'Tracks',
      'queue.title': 'Track list',
      'queue.close': 'Close tracks',
      'queue.trackLabel': 'Track {n}',
      'queue.trackSub': 'CD-DA · 44.1 kHz',
      'queue.count': '{n} tracks · {duration}',
      'queue.empty': 'No playable tracks',
      'queue.lossless': 'CD-DA · Lossless passthrough',
      'queue.local': 'Local audio',
      'mode.standard': 'Standard',
      'mode.low': 'Quiet low',
      'mode.preload': 'Preload',
      'mode.standard.name': 'Standard',
      'mode.standard.desc': 'Reads at the drive’s standard speed. Plug in and listen.',
      'mode.standard.short': 'Plug in and listen',
      'mode.low.name': 'Quiet low speed',
      'mode.low.desc': 'Uses the lowest spindle speed; speeds up automatically if reading falls behind.',
      'mode.low.short': 'Lowest speed, quietest',
      'mode.preload.name': 'Preload',
      'mode.preload.desc': 'Caches audio locally first, then stops the drive completely.',
      'mode.preload.short': 'Cache first, drive stops',
      'mode.tip': 'Takes effect immediately and can be switched anytime during playback.',
      'sheet.eyebrow': 'Drive',
      'sheet.title': 'Read mode',
      'preload.building': 'Preload {percent}%',
      'preload.note': 'Preloading {current}/{total} · {percent}%',
      'preload.failedNote': 'Preload failed, check diagnostics',
      'settings.title': 'Settings',
      'nav.appearance': 'Appearance',
      'nav.playback': 'Playback',
      'nav.performance': 'Performance',
      'nav.drive': 'Drive & cache',
      'nav.system': 'System',
      'nav.about': 'About',
      'appearance.title': 'Appearance',
      'theme.name': 'Theme',
      'theme.desc': 'Dark for night listening; light feels airier in bright rooms',
      'theme.dark': 'Dark',
      'theme.light': 'Light',
      'palette.name': 'Accent palette',
      'palette.desc': 'Controls glow, vinyl label and accent colors',
      'palette.auto': 'Auto',
      'palette.autoTitle': 'Follow disc',
      'palette.aurora': 'Aurora',
      'palette.rose': 'Rose',
      'palette.amber': 'Amber',
      'palette.celadon': 'Celadon',
      'palette.dusk': 'Dusk',
      'accent.name': 'Custom accent',
      'accent.desc': 'Build your own gradient from two colors and adjust intensity',
      'accent.colorName': 'Gradient colors',
      'accent.colorDesc': 'Enter a hex value like #F4B39C, or pick a color directly',
      'accent.startAria': 'Gradient start color',
      'accent.startHexAria': 'Start color hex value',
      'accent.endAria': 'Gradient end color',
      'accent.endHexAria': 'End color hex value',
      'accent.strength': 'Intensity',
      'cover.name': 'Cover display',
      'cover.desc': 'When a cover exists, show the vinyl as a round cover',
      'cover.auto': 'Auto',
      'cover.cover': 'Always cover',
      'cover.vinyl': 'Always vinyl',
      'lyrics.name': 'Lyrics size',
      'lyrics.desc': 'Adjust the lyric text size on the playback page',
      'lyrics.small': 'Small',
      'lyrics.normal': 'Normal',
      'lyrics.large': 'Large',
      'motion.name': 'Animated background',
      'motion.desc': 'Aurora glows drift slowly; disable to save power',
      'playback.title': 'Playback',
      'playback.speed.name': 'Default read mode',
      'playback.speed.desc': 'Drive strategy used each time a disc is inserted',
      'playback.speed.low': 'Low',
      'playback.precache.name': 'Auto preload on insert',
      'playback.precache.desc': 'Cache audio locally right after insertion for quieter playback',
      'playback.loop.name': 'When a track ends',
      'playback.loop.desc': 'Keep playing or stop after one track',
      'playback.loop.off': 'Stop',
      'playback.loop.list': 'Loop list',
      'playback.loop.one': 'Loop one',
      'playback.volume.name': 'Volume',
      'playback.volume.desc': 'Stays in sync with the player bar volume',
      'perf.title': 'Performance & motion',
      'perf.low.name': 'Low performance mode',
      'perf.low.desc': 'Disables blur, glow and all animations; best for older devices',
      'perf.viz.name': 'Spectrum visualizer',
      'perf.viz.desc': 'Shows a live spectrum under the lyrics while playing',
      'perf.seek.name': 'Seek lyrics preview (experimental)',
      'perf.seek.desc': 'Lyrics jump to the matching line in real time while dragging the progress bar',
      'perf.rich.name': 'Richer animations (experimental)',
      'perf.rich.desc': 'Adds more ornate transitions and details for a silkier experience',
      'drive.title': 'Drive & cache',
      'drive.current': 'Current disc',
      'drive.none': 'No disc inserted',
      'drive.eject': 'Eject',
      'drive.cache': 'Local cache',
      'drive.clear': 'Clear',
      'system.title': 'System & diagnostics',
      'system.lang.name': 'Interface language',
      'system.lang.desc': 'Takes effect immediately; choose Chinese or English',
      'system.lang.zh': '中文',
      'system.lang.en': 'English',
      'system.autoplay.name': 'Open when a disc is inserted',
      'system.autoplay.desc': 'Registers with Windows AutoPlay for audio CDs, DVD audio and data discs',
      'system.reregister.name': 'Re-register auto-play',
      'system.reregister.desc': 'Use this if DiscRipple is missing from AutoPlay after moving the app',
      'system.reregister.btn': 'Re-register',
      'system.logs.name': 'Diagnostic logs',
      'system.logs.desc': 'If something goes wrong, send the log files to the developer',
      'about.name': 'DiscRipple · 碟漾',
      'about.version': 'Version {v}',
      'about.desc': 'A local music player built for listening on a PC optical drive. All audio, covers and lyrics are read locally; nothing is uploaded.',
      'about.author': 'Original author on GitHub',
      'about.github': 'Open profile',
      'about.feedback': 'Feedback',
      'about.feedbackDesc': 'Attaching diagnostics helps locate issues faster',
      'about.logs': 'Open logs',
      'about.foot': '© 2026 DiscRipple 碟漾',
      'about.thanks': 'Thanks to everyone who still keeps their discs',
      'about.oss.title': 'Open-source projects',
      'about.oss.desc': 'This app is built with the following open-source or freely distributed projects. Thanks to their authors.',
      'about.oss.webviewNote': 'The SDK is BSD-3-Clause; the WebView2 Runtime is provided by Microsoft under its own terms',
      'about.oss.frontend': 'Vanilla frontend',
      'about.oss.frontendDesc': 'HTML / CSS / JavaScript, no third-party frontend libraries',
      'fmt.zero': '0 min',
      'fmt.hours': '{h} hr {m} min',
      'fmt.minutes': '{m} min',
      'toast.audioCd': 'Audio CD detected',
      'toast.dvd': 'DVD video disc detected',
      'toast.data': 'Data disc detected',
      'toast.audioFiles': '{n} audio files',
      'toast.selectTracks': 'Select tracks',
      'toast.preloadDone': 'Preload complete',
      'toast.preloadDoneSub': 'Switched to local cache; the drive can rest now',
      'toast.preloadFail': 'Preload failed',
      'toast.playFail': 'Unable to start playback',
      'toast.playFailSub': 'Make sure the disc is still in the drive; details were written to the log',
      'toast.logs': 'View logs',
      'toast.playing': 'Now playing',
      'toast.audioFail': 'Failed to read track',
      'toast.audioFailSub': 'Details were written to the log; open it from the right',
      'toast.cacheCleared': 'Cache cleared',
      'toast.cacheClearedSub': 'Local space has been freed',
      'toast.autoplayOn': 'Auto-play enabled',
      'toast.autoplayOff': 'Auto-play disabled',
      'toast.settingFail': 'Failed to save',
      'toast.modeFail': 'Could not switch mode',
      'toast.mode': 'Read mode',
      'toast.registerOk': 'Auto-play re-registered',
      'toast.registerFail': 'Registration failed',
      'toast.registerHint': 'DiscRipple will open when a disc is inserted',
      'toast.demo': 'Demo mode',
      'toast.demoAutoplay': 'Auto-play registers in the packaged app',
      'toast.demoLogs': 'Logs are available in the packaged app',
      'toast.demoEject': 'No real drive to eject',
      'toast.ejectOk': 'Disc ejected',
      'toast.ejectFail': 'Eject failed',
      'toast.openFail': 'Failed to open',
      'toast.logsOpened': 'Logs folder opened',
      'toast.github': 'Original author on GitHub',
      'toast.precacheOn': 'Auto preload enabled',
      'toast.precacheOff': 'Auto preload disabled',
      'toast.precacheHint': 'Takes effect on the next disc insert',
      'oobe.welcome.eyebrow': 'Welcome',
      'oobe.welcome.title': 'DiscRipple 碟漾',
      'oobe.welcome.sub': 'Let old discs ripple across a new screen.',
      'oobe.welcome.desc': 'A few quick steps to get started; you can change everything later in Settings.',
      'oobe.language.eyebrow': 'Language',
      'oobe.language.title': 'Choose your language',
      'oobe.language.desc': 'You can switch anytime under Settings › System.',
      'oobe.style.eyebrow': 'Style',
      'oobe.style.title': 'Pick your style',
      'oobe.style.desc': 'Preview themes and palettes now; custom gradients come later.',
      'oobe.autoplay.eyebrow': 'Auto-play',
      'oobe.autoplay.title': 'Play automatically on insert',
      'oobe.autoplay.desc': 'When enabled, Windows opens DiscRipple and starts playing as soon as a CD or DVD is inserted.',
      'oobe.autoplay.on': 'Enable auto-play',
      'oobe.autoplay.onDesc': 'Recommended — insert a disc and listen',
      'oobe.autoplay.off': 'Not now',
      'oobe.autoplay.offDesc': 'You can enable it later in Settings',
      'oobe.speed.eyebrow': 'Read mode',
      'oobe.speed.title': 'Default read mode',
      'oobe.speed.desc': 'How the drive works each time a disc is inserted; switch anytime during playback.',
      'oobe.perf.eyebrow': 'Performance',
      'oobe.perf.title': 'Enable high-performance features?',
      'oobe.perf.desc': 'Includes spectrum, glow, richer animations and seek lyrics preview. Choose light mode to save resources.',
      'oobe.perf.on': 'Enable all features',
      'oobe.perf.onDesc': 'Spectrum · glow · rich motion · seek lyrics preview',
      'oobe.perf.off': 'Light mode',
      'oobe.perf.offDesc': 'Turn effects off for smoothness and battery life',
      'oobe.done.eyebrow': 'Done',
      'oobe.done.title': 'All set',
      'oobe.done.desc': 'Insert a disc and let DiscRipple sing those old days back in a glow.',
      'oobe.done.hint': 'Every option can be adjusted later in Settings.',
      'oobe.back': 'Back',
      'oobe.next': 'Continue',
      'oobe.finish': 'Start listening',
      'oobe.step': 'Step {n} of {m}'
    }
  };

  let lang = 'zh';

  function t(key, vars) {
    const dict = I18N[lang] || I18N.zh;
    let text = dict[key];
    if (text == null) text = I18N.zh[key];
    if (text == null) return key;
    if (vars) {
      Object.keys(vars).forEach((name) => {
        text = text.split('{' + name + '}').join(String(vars[name]));
      });
    }
    return text;
  }

  // 服务端返回的提示为中文，英文界面下改用本地文案
  function serverText(message, fallback) {
    if (lang === 'en') return fallback || '';
    return message || fallback || '';
  }

  function applyLanguage() {
    document.documentElement.lang = lang === 'zh' ? 'zh-CN' : 'en';
    document.querySelectorAll('[data-i18n]').forEach((el) => {
      el.textContent = t(el.dataset.i18n);
    });
    document.querySelectorAll('[data-i18n-aria]').forEach((el) => {
      el.setAttribute('aria-label', t(el.dataset.i18nAria));
    });
    document.querySelectorAll('[data-i18n-title]').forEach((el) => {
      el.setAttribute('title', t(el.dataset.i18nTitle));
    });

    updateDriveIndicator(state.drives.find((d) => d.letter === state.activeDrive) || state.drives[0]);
    if (state.disc) {
      state.queue = buildQueue(state.disc);
      renderDisc();
      renderQueue();
      renderMini();
      updateDiscChips(state.drives.find((d) => d.letter === state.disc.letter));
      updateModeUi(state.cachePhase === 'building' ? { state: 'building', progress: 0 } : { state: 'none' });
    }
    syncSettingsUi();
    updateOobe();
  }

  function hexToRgb(hex) {
    let text = String(hex || '').trim().replace('#', '');
    if (text.length === 3) text = text.split('').map((c) => c + c).join('');
    if (!/^[0-9a-fA-F]{6}$/.test(text)) return null;
    return [parseInt(text.slice(0, 2), 16), parseInt(text.slice(2, 4), 16), parseInt(text.slice(4, 6), 16)];
  }

  function rgbToHex(rgb) {
    return '#' + rgb.map((v) => Math.max(0, Math.min(255, Math.round(v))).toString(16).padStart(2, '0')).join('').toUpperCase();
  }

  function mixColor(from, to, ratio) {
    const a = hexToRgb(from);
    const b = hexToRgb(to);
    if (!a || !b) return to;
    const t = Math.max(0, Math.min(1, ratio));
    return rgbToHex(a.map((v, i) => v + (b[i] - v) * t));
  }

  const isHexColor = (value) => /^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$/.test(String(value || '').trim());

  const MOCK_COVER = 'data:image/svg+xml;utf8,' + encodeURIComponent(`
    <svg xmlns="http://www.w3.org/2000/svg" width="600" height="600">
      <defs>
        <linearGradient id="g" x1="0" y1="0" x2="1" y2="1">
          <stop offset="0" stop-color="#f7c3a4"/><stop offset="0.55" stop-color="#c9a8e8"/><stop offset="1" stop-color="#8fa9ea"/>
        </linearGradient>
      </defs>
      <rect width="600" height="600" fill="url(#g)"/>
      <circle cx="430" cy="160" r="220" fill="rgba(255,255,255,0.18)"/>
      <circle cx="140" cy="470" r="260" fill="rgba(20,16,40,0.22)"/>
      <text x="58" y="300" font-family="Segoe UI, sans-serif" font-size="46" fill="rgba(35,25,45,0.82)">Nocturne</text>
      <text x="58" y="348" font-family="Segoe UI, sans-serif" font-size="22" letter-spacing="6" fill="rgba(35,25,45,0.55)">AUDIO CD</text>
    </svg>`);

  /* ---------------- 模拟数据（仅 ?mock=1 预览用） ---------------- */

  const MOCK_TRACKS = [226000, 198000, 254000, 241000, 312000, 205000, 288000, 232000, 267000, 219000, 301000, 244000];

  function mockToc() {
    const tracks = MOCK_TRACKS.map((ms, i) => ({
      number: i + 1,
      durationMs: ms,
      startMs: MOCK_TRACKS.slice(0, i).reduce((a, b) => a + b, 0)
    }));
    return { tracks, totalMs: MOCK_TRACKS.reduce((a, b) => a + b, 0) };
  }

  function mockState() {
    return {
      version: '1.1.0',
      language: state.settings.language || 'zh',
      oobeCompleted: true,
      autoplay: false,
      activeDrive: 'D:',
      settings: Object.assign({}, state.settings),
      cacheSize: 268435456,
      diagnostics: { logDir: 'C:\\Users\\you\\AppData\\Local\\ShiGuang\\logs' },
      drives: [{
        letter: 'D:', name: 'D 盘驱动器', isReady: true, volumeLabel: '',
        mediaKind: 'audio-cd', mediaId: 'cd:mock', toc: mockToc(),
        cache: { state: 'none', progress: 0, totalTracks: 12 },
        palette: 0
      }]
    };
  }

  function mockDisc() {
    return {
      letter: 'D:', mediaKind: 'audio-cd', mediaId: 'cd:mock', volumeLabel: '',
      toc: mockToc(), files: []
    };
  }

  /* ---------------- 轮询 ---------------- */

  async function poll() {
    try {
      const snapshot = MOCK ? mockState() : await get('/api/state');
      applyState(snapshot);
      if (!MOCK) {
        const active = snapshot.drives.find((d) => d.letter === snapshot.activeDrive);
        if (active && active.isReady && active.mediaId && active.mediaId !== state.mediaId) {
          await loadDisc(active.letter);
        } else if ((!active || !active.isReady) && state.mediaId) {
          clearDisc();
        }
      }
    } catch {
      // 主进程启动中，静默重试
    } finally {
      state.pollTimer = setTimeout(poll, 2000);
    }
  }

  function applyState(snapshot) {
    state.autoplay = !!snapshot.autoplay;
    if (snapshot.version) state.version = snapshot.version;
    state.drives = snapshot.drives || [];
    state.activeDrive = snapshot.activeDrive;
    const settings = snapshot.settings || {};
    let languageChanged = false;

    // 首次向导显示期间，不让轮询覆盖用户正在选择的本地设置
    if (!state.oobeVisible) {
      state.settings.speedMode = settings.speedMode || 'standard';
      state.settings.volume = typeof settings.volume === 'number' ? settings.volume : 0.85;
      state.settings.theme = settings.theme === 'light' ? 'light' : 'dark';
      state.settings.palette = typeof settings.palette === 'number' ? settings.palette : -1;
      state.settings.customAccent = !!settings.customAccent;
      state.settings.accentA = settings.accentA || '#f4b39c';
      state.settings.accentB = settings.accentB || '#b9a6ea';
      state.settings.accentStrength = typeof settings.accentStrength === 'number' ? settings.accentStrength : 1;
      state.settings.coverMode = settings.coverMode || 'auto';
      state.settings.lyricsScale = typeof settings.lyricsScale === 'number' ? settings.lyricsScale : 1;
      state.settings.backgroundMotion = settings.backgroundMotion !== false;
      state.settings.visualizerEnabled = settings.visualizerEnabled !== false;
      state.settings.autoPrecache = !!settings.autoPrecache;
      state.settings.loopMode = settings.loopMode || 'list';
      state.settings.richMotion = !!settings.richMotion;
      state.settings.seekLyricsPreview = !!settings.seekLyricsPreview;

      const preferred = snapshot.language === 'en' || settings.language === 'en' ? 'en' : 'zh';
      state.settings.language = preferred;
      if (preferred !== lang) {
        lang = preferred;
        languageChanged = true;
      }
    }

    state.oobeCompleted = snapshot.oobeCompleted !== false;
    if ((!state.oobeCompleted || state.forceOobe) && !state.oobeVisible) {
      state.forceOobe = false;
      showOobe();
    }

    if (snapshot.diagnostics && snapshot.diagnostics.logDir) {
      $('log-path').textContent = snapshot.diagnostics.logDir;
    }

    if (settings.performanceMode !== state.settings.performanceMode) {
      state.settings.performanceMode = !!settings.performanceMode;
      document.body.classList.toggle('perf', state.settings.performanceMode);
      $('switch-perf').setAttribute('aria-checked', String(state.settings.performanceMode));
    }
    if (!state.audioVolumeSet) {
      audio.volume = state.settings.volume;
      $('volume').value = Math.round(state.settings.volume * 100);
      $('volume').style.setProperty('--vol', (state.settings.volume * 100) + '%');
      state.audioVolumeSet = true;
    }

    $('switch-autoplay').setAttribute('aria-checked', String(state.autoplay));
    $('cache-size').textContent = formatBytes(snapshot.cacheSize || 0);

    const active = state.drives.find((d) => d.letter === snapshot.activeDrive) || state.drives[0];
    updateDriveIndicator(active);
    $('settings-disc').textContent = active && active.isReady
      ? `${active.letter} · ${active.volumeLabel || (active.mediaKind === 'audio-cd' ? t('kind.audioCd') : t('kind.ready'))}`
      : t('drive.none');
    if (active && active.palette != null) state.discPalette = active.palette;
    applyAppearance();
    syncSettingsUi();
    if (languageChanged) applyLanguage();

    const cache = active && active.cache ? active.cache : { state: 'none', progress: 0 };
    const wasBuilding = state.cachePhase === 'building';
    state.cachePhase = cache.state;

    if (wasBuilding && cache.state === 'ready') {
      showToast(t('toast.preloadDone'), t('toast.preloadDoneSub'));
      if (state.queue.length) reloadFromCache();
      updateCover(state.queue[state.index]);
    } else if (wasBuilding && cache.state === 'error') {
      showToast(t('toast.preloadFail'), serverText(cache.message, t('preload.failedNote')));
    }

    updateModeUi(cache, active);
    updateDiscChips(active);
  }

  function replaceClass(names, pattern, next) {
    const list = names.split(/\s+/).filter(Boolean).filter((name) => !pattern.test(name));
    list.push(next);
    return list.join(' ');
  }

  function applyAppearance() {
    const body = document.body;
    const palette = state.settings.palette >= 0 ? state.settings.palette : (state.discPalette || 0);
    body.className = replaceClass(body.className, /palette-\d/, 'palette-' + palette);
    body.classList.toggle('theme-light', state.settings.theme === 'light');
    body.classList.toggle('perf', !!state.settings.performanceMode);
    body.classList.toggle('no-motion', !state.settings.backgroundMotion);
    body.classList.toggle('rich-motion', !!state.settings.richMotion);
    document.documentElement.style.setProperty('--lyrics-scale', String(state.settings.lyricsScale || 1));
    applyCustomAccent();
  }

  function applyCustomAccent() {
    const body = document.body;
    if (!state.settings.customAccent) {
      body.style.removeProperty('--a1');
      body.style.removeProperty('--a2');
      body.style.removeProperty('--a3');
      return;
    }

    const bg = getComputedStyle(body).getPropertyValue('--bg').trim() || '#0b0b0f';
    const strength = Math.max(0.2, Math.min(1.2, state.settings.accentStrength || 1));
    const mix = Math.min(1, strength);
    let a1 = mixColor(bg, state.settings.accentA, mix);
    let a2 = mixColor(bg, state.settings.accentB, mix);
    if (strength > 1) {
      const boost = ((strength - 1) / 0.2) * 0.25;
      a1 = mixColor(a1, '#ffffff', boost);
      a2 = mixColor(a2, '#ffffff', boost);
    }
    body.style.setProperty('--a1', a1);
    body.style.setProperty('--a2', a2);
    body.style.setProperty('--a3', mixColor(a2, '#ffffff', 0.2));
  }

  function setSegmented(id, value) {
    const root = $(id);
    if (!root) return;
    root.querySelectorAll('button').forEach((btn) => {
      btn.classList.toggle('active', btn.dataset.value === String(value));
    });
  }

  function syncSettingsUi() {
    setSegmented('theme-mode', state.settings.theme);
    setSegmented('cover-mode', state.settings.coverMode);
    setSegmented('lyrics-size', String(state.settings.lyricsScale));
    setSegmented('default-speed', state.settings.speedMode);
    setSegmented('loop-mode', state.settings.loopMode);
    setSegmented('language-mode', lang);
    document.querySelectorAll('#palette-picker .swatch').forEach((btn) => {
      btn.classList.toggle('active', Number(btn.dataset.palette) === state.settings.palette);
    });
    $('switch-motion').setAttribute('aria-checked', String(state.settings.backgroundMotion));
    $('switch-viz').setAttribute('aria-checked', String(state.settings.visualizerEnabled));
    $('switch-autoprecache').setAttribute('aria-checked', String(state.settings.autoPrecache));
    $('switch-perf').setAttribute('aria-checked', String(state.settings.performanceMode));
    $('switch-seek-preview').setAttribute('aria-checked', String(!!state.settings.seekLyricsPreview));
    $('switch-rich-motion').setAttribute('aria-checked', String(!!state.settings.richMotion));
    $('switch-custom-accent').setAttribute('aria-checked', String(state.settings.customAccent));
    $('custom-accent-editor').classList.toggle('disabled', !state.settings.customAccent);
    $('settings-volume').value = Math.round(state.settings.volume * 100);

    const accentA = (state.settings.accentA || '#f4b39c').toUpperCase();
    const accentB = (state.settings.accentB || '#b9a6ea').toUpperCase();
    if (document.activeElement !== $('accent-a')) $('accent-a').value = accentA;
    if (document.activeElement !== $('accent-b')) $('accent-b').value = accentB;
    $('accent-color-a').value = accentA.toLowerCase();
    $('accent-color-b').value = accentB.toLowerCase();
    const strength = Math.round((state.settings.accentStrength || 1) * 100);
    $('accent-strength').value = strength;
    $('accent-strength-value').textContent = strength + '%';

    $('about-version').textContent = t('about.version', { v: state.version });
    $('settings-version').textContent = 'v' + state.version;
  }

  let settingsSaveTimer = 0;
  function saveSettings(patch) {
    Object.assign(state.settings, patch);
    applyAppearance();
    syncSettingsUi();
    if (MOCK) return;
    clearTimeout(settingsSaveTimer);
    settingsSaveTimer = setTimeout(() => {
      post('/api/settings', patch).catch(() => {});
    }, 200);
  }

  function openSettings() {
    const page = $('settings-page');
    page.hidden = false;
    page.setAttribute('aria-hidden', 'false');
    syncSettingsUi();
    requestAnimationFrame(() => document.body.classList.add('settings-open'));
  }

  function closeSettings() {
    const page = $('settings-page');
    document.body.classList.remove('settings-open');
    page.setAttribute('aria-hidden', 'true');
    setTimeout(() => {
      if (!document.body.classList.contains('settings-open')) page.hidden = true;
    }, 380);
  }

  function setFullscreenUi(on) {
    state.fullscreen = on;
    document.body.classList.toggle('fullscreen', on);
    $('btn-exit-fullscreen').hidden = !on;
  }

  function toggleFullscreen() {
    const next = !state.fullscreen;
    setFullscreenUi(next);
    if (bridge) winControl('fullscreen', { value: next });
  }

  function updateDriveIndicator(active) {
    const el = $('drive-indicator');
    if (!el) return;
    const setText = (className, text) => {
      el.className = className;
      el.innerHTML = '<i></i>';
      const label = document.createElement('span');
      label.textContent = text;
      el.appendChild(label);
    };

    if (!state.drives.length) {
      setText('drive-indicator', t('drive.none'));
      return;
    }
    if (active && active.isReady) {
      const kind = active.mediaKind === 'audio-cd' ? t('kind.audioCd')
        : active.mediaKind === 'data' ? t('kind.data')
        : active.mediaKind === 'dvd-video' ? t('kind.dvd') : t('kind.ready');
      setText('drive-indicator ready', `${active.letter} · ${kind}`);
    } else {
      const letter = active ? active.letter : state.drives[0].letter;
      setText('drive-indicator', `${letter} · ${t('drive.emptyLabel')}`);
    }
  }

  /* ---------------- 光盘装载 ---------------- */

  async function loadDisc(letter) {
    let info;
    try {
      info = MOCK ? mockDisc() : await get('/api/disc?drive=' + encodeURIComponent(letter));
    } catch {
      return;
    }

    const isNew = state.mediaId !== info.mediaId;
    state.disc = info;
    state.mediaId = info.mediaId;
    state.index = -1;
    state.queue = buildQueue(info);
    state.lrcLines = [];
    state.lrcIndex = -1;
    state.mockTime = 0;

    renderDisc();
    renderQueue();
    renderMini();
    updateDiscChips(state.drives.find((d) => d.letter === letter));
    resetCover();

    if (info.mediaKind === 'audio-cd') {
      if (isNew) {
        showToast(t('toast.audioCd'), t('disc.subCd', { n: state.queue.length, duration: fmtLong(totalMs() / 1000) }));
      }
    } else if (isNew) {
      const label = info.mediaKind === 'dvd-video' ? t('toast.dvd') : t('toast.data');
      showToast(label, t('toast.audioFiles', { n: state.queue.length }), {
        action: state.queue.length ? t('toast.selectTracks') : null,
        actionType: 'queue'
      });
    }

    if (state.queue.length) {
      if (state.pendingAutoPlay) playIndex(0, false);
      else selectIndex(0);
    }

    state.pendingAutoPlay = false;
  }

  function clearDisc() {
    state.disc = null;
    state.mediaId = '';
    state.queue = [];
    state.index = -1;
    state.lrcLines = [];
    state.lrcIndex = -1;
    resetCover();
    stopAudio();
    setDrawer(false);
    document.body.classList.add('no-disc');
    $('now').hidden = true;
    $('player-bar').hidden = true;
    $('empty-state').hidden = false;
    $('queue-list').innerHTML = '';
  }

  function buildQueue(info) {
    if (info.mediaKind === 'audio-cd' && info.toc) {
      return info.toc.tracks.map((track) => ({
        id: 'cd-' + track.number,
        kind: 'cdda',
        track: track.number,
        title: t('queue.trackLabel', { n: pad(track.number) }),
        subtitle: t('queue.trackSub'),
        durationMs: track.durationMs
      }));
    }
    return (info.files || []).map((f) => ({
      id: 'file-' + f.relativePath,
      kind: 'file',
      path: f.relativePath,
      title: f.name,
      subtitle: f.extension ? f.extension.toUpperCase() : 'Audio',
      durationMs: 0
    }));
  }

  const totalMs = () => state.queue.reduce((sum, item) => sum + (item.durationMs || 0), 0);

  /* ---------------- 渲染 ---------------- */

  function renderDisc() {
    const info = state.disc;
    if (!info) return;
    document.body.classList.remove('no-disc');
    $('empty-state').hidden = true;
    $('now').hidden = false;
    $('player-bar').hidden = false;

    const kindText = info.mediaKind === 'audio-cd' ? t('kind.audioCd')
      : info.mediaKind === 'dvd-video' ? t('kind.dvd')
      : info.mediaKind === 'data' ? t('kind.data') : t('kind.ready');
    const title = info.volumeLabel || (info.mediaKind === 'audio-cd' ? t('disc.untitledCd') : t('disc.untitled'));
    const sub = info.mediaKind === 'audio-cd'
      ? t('disc.subCd', { n: state.queue.length, duration: fmtLong(totalMs() / 1000) })
      : t('disc.subFiles', { n: state.queue.length });

    $('disc-eyebrow').textContent = kindText;
    $('disc-title').textContent = title;
    $('disc-sub').textContent = sub;
    $('disc-label-eyebrow').textContent = info.mediaKind === 'audio-cd' ? t('disc.labelCd') : t('disc.labelDisc');
    $('disc-label-name').textContent = title;
    $('queue-title').textContent = info.mediaKind === 'audio-cd' ? t('disc.queueTracks') : t('disc.queueFiles');
    updateDiscLabelTrack();
  }

  function updateDiscLabelTrack() {
    const item = state.queue[state.index];
    $('disc-label-track').textContent = item ? pad(item.track || state.index + 1) : '—';
  }

  function renderQueue() {
    const list = $('queue-list');
    list.innerHTML = '';
    state.queue.forEach((item, index) => {
      const row = document.createElement('button');
      row.className = 'track' + (index === state.index ? ' active' : '');

      const num = document.createElement('span');
      num.className = 'track-num';
      if (index === state.index) {
        num.innerHTML = '<span class="eq"><span></span><span></span><span></span></span>';
      } else {
        num.textContent = pad(item.track || index + 1);
      }

      const main = document.createElement('span');
      main.className = 'track-main';
      const titleEl = document.createElement('span');
      titleEl.className = 'track-title';
      titleEl.textContent = item.title;
      const subEl = document.createElement('span');
      subEl.className = 'track-sub';
      subEl.textContent = item.subtitle;
      main.appendChild(titleEl);
      main.appendChild(subEl);

      const dur = document.createElement('span');
      dur.className = 'track-dur';
      dur.textContent = item.durationMs ? fmt(item.durationMs / 1000) : '—';

      row.appendChild(num);
      row.appendChild(main);
      row.appendChild(dur);
      row.addEventListener('click', () => {
        playIndex(index);
        setDrawer(false);
      });
      list.appendChild(row);
    });

    const foot = $('queue-foot');
    foot.innerHTML = '';
    const left = document.createElement('span');
    left.textContent = state.queue.length
      ? t('queue.count', { n: state.queue.length, duration: fmtLong(totalMs() / 1000) })
      : t('queue.empty');
    const right = document.createElement('span');
    right.textContent = state.disc && state.disc.mediaKind === 'audio-cd' ? t('queue.lossless') : t('queue.local');
    foot.appendChild(left);
    foot.appendChild(right);
  }

  function renderMini() {
    const item = state.queue[state.index];
    if (!item) {
      $('mini-title').textContent = t('mini.notPlaying');
      $('mini-sub').textContent = '—';
      return;
    }
    $('mini-title').textContent = item.title;
    const sub = state.disc ? (state.disc.volumeLabel || (state.disc.mediaKind === 'audio-cd' ? t('kind.audioCd') : t('kind.ready'))) : '';
    $('mini-sub').textContent = sub + ' · ' + item.subtitle;
  }

  function updateDiscChips(active) {
    if (!state.disc) return;
    const mode = state.settings.speedMode;
    $('chip-mode-text').textContent = mode === 'standard' ? t('chip.standard')
      : mode === 'low' ? t('chip.low') : t('chip.preload');
    const cache = active && active.cache ? active.cache : { state: 'none' };
    $('chip-cache').hidden = cache.state !== 'ready';
    $('chip-track-count').textContent = state.disc.mediaKind === 'audio-cd'
      ? t('chip.trackCountCd', { n: state.queue.length, duration: fmtLong(totalMs() / 1000) })
      : t('chip.trackCountFiles', { n: state.queue.length });
  }

  function updateModeUi(cache, active) {
    const mode = state.settings.speedMode;
    const pill = $('mode-pill');
    if (!pill) return;
    pill.className = 'mode-pill' + (mode === 'low' ? ' low' : mode === 'preload' ? ' preload' : '');
    const percent = Math.round((cache && cache.progress || 0) * 100);
    let label = mode === 'low' ? t('mode.low') : mode === 'preload' ? t('mode.preload') : t('mode.standard');
    if (cache && cache.state === 'building') {
      pill.classList.add('busy');
      label = t('preload.building', { percent });
    }
    $('mode-label').textContent = label;

    document.querySelectorAll('.mode-option').forEach((option) => {
      option.classList.toggle('selected', option.dataset.mode === mode);
    });

    const note = $('queue-note');
    if (cache && cache.state === 'building') {
      note.hidden = false;
      note.textContent = t('preload.note', {
        current: cache.currentTrack || 0,
        total: cache.totalTracks || state.queue.length,
        percent: Math.round((cache.progress || 0) * 100)
      });
    } else if (cache && cache.state === 'error') {
      note.hidden = false;
      note.textContent = cache.message || t('preload.failedNote');
    } else {
      note.hidden = true;
    }
  }

  /* ---------------- 封面 ---------------- */

  function coverUrlFor(item) {
    const drive = encodeURIComponent(state.disc ? state.disc.letter : (state.activeDrive || 'D:'));
    if (state.disc && state.disc.mediaKind === 'audio-cd') return `/api/cover?drive=${drive}`;
    if (item && item.kind === 'file') return `/api/cover?drive=${drive}&p=${b64url(item.path)}`;
    return `/api/cover?drive=${drive}`;
  }

  function resetCover() {
    state.coverToken++;
    const img = $('disc-cover');
    img.hidden = true;
    img.removeAttribute('src');
    $('disc').classList.remove('has-art');
    $('mini-art').style.backgroundImage = '';
  }

  function updateCover(item) {
    if (!state.disc) return;
    if (state.settings.coverMode === 'vinyl') { resetCover(); return; }
    let url = MOCK ? (MOCK_ART ? MOCK_COVER : null) : coverUrlFor(item);
    if (!url) { resetCover(); return; }

    const token = ++state.coverToken;
    const probe = new Image();
    probe.onload = () => {
      if (token !== state.coverToken) return;
      const img = $('disc-cover');
      img.src = url;
      img.hidden = false;
      $('disc').classList.add('has-art');
      $('mini-art').style.backgroundImage = `url("${url}")`;
    };
    probe.onerror = () => {
      if (token === state.coverToken) resetCover();
    };
    probe.src = url;
  }

  /* ---------------- 侧边栏 ---------------- */

  function setDrawer(open) {
    state.drawerOpen = open;
    document.body.classList.toggle('drawer-open', open);
    $('queue-drawer').setAttribute('aria-hidden', String(!open));
  }

  const toggleDrawer = () => setDrawer(!state.drawerOpen);

  /* ---------------- 播放 ---------------- */

  function sourceFor(item) {
    const drive = encodeURIComponent(state.disc ? state.disc.letter : (state.activeDrive || 'D:'));
    if (item.kind === 'cdda') return `/media/cdda?drive=${drive}&track=${item.track}`;
    return `/media/file?drive=${drive}&p=${b64url(item.path)}`;
  }

  function selectIndex(index) {
    const item = state.queue[index];
    if (!item) return;
    state.index = index;
    renderQueue();
    renderDisc();
    renderMini();
    updateDiscLabelTrack();
    loadLyrics(item);
    updateCover(item);
    updateProgress();
  }

  function playIndex(index, notify) {
    const item = state.queue[index];
    if (!item) return;
    selectIndex(index);

    if (MOCK) {
      setPlayingState(true);
      startMockClock();
      return;
    }

    state.pendingSeek = null;
    state.pendingSeekTo = null;
    audio.src = sourceFor(item);
    audio.load();
    audio.play().catch(() => {
      setPlayingState(false);
      showToast(t('toast.playFail'), t('toast.playFailSub'), {
        action: t('toast.logs'),
        actionType: 'logs'
      });
    });
    if (notify) showToast(t('toast.playing'), item.title);
  }

  function startMockClock() {
    clearInterval(state.mockTimer);
    state.mockTimer = setInterval(() => {
      if (!state.playing) return;
      const duration = currentDuration();
      state.mockTime += 0.3;
      if (duration && state.mockTime >= duration) state.mockTime = 0;
      updateProgress();
    }, 300);
  }

  function togglePlay() {
    if (!state.queue.length) return;
    if (state.index < 0) {
      playIndex(0);
      return;
    }
    if (MOCK) {
      setPlayingState(!state.playing);
      return;
    }
    if (audio.paused) audio.play().catch(() => {});
    else audio.pause();
  }

  function setPlayingState(playing) {
    state.playing = playing;
    document.body.classList.toggle('playing', playing);
    if (playing) startVisualizer(); else stopVisualizer();
    updateMediaSession();
  }

  function nextTrack() {
    if (state.index + 1 < state.queue.length) playIndex(state.index + 1);
  }

  function prevTrack() {
    if (MOCK) {
      if (state.index > 0) playIndex(state.index - 1);
      return;
    }
    if (audio.currentTime > 3) {
      audio.currentTime = 0;
      return;
    }
    if (state.index > 0) playIndex(state.index - 1);
  }

  function stopAudio() {
    try {
      audio.pause();
      audio.removeAttribute('src');
      audio.load();
    } catch { /* 忽略 */ }
    setPlayingState(false);
  }

  function currentDuration() {
    const item = state.queue[state.index];
    if (item && item.durationMs) return item.durationMs / 1000;
    return isFinite(audio.duration) ? audio.duration : 0;
  }

  function updateProgress() {
    const duration = currentDuration();
    const current = MOCK ? (state.mockTime || 0) : (audio.currentTime || 0);
    const ratio = duration ? Math.min(1, Math.max(0, current / duration)) : 0;

    $('progress-fill').style.width = (ratio * 100) + '%';
    $('progress-knob').style.left = (ratio * 100) + '%';
    $('time-cur').textContent = fmt(current);
    $('time-total').textContent = fmt(duration);
    updateLyrics(current);
  }

  let rafId = 0;
  function tick() {
    if (!state.playing) return;
    updateProgress();
    rafId = requestAnimationFrame(tick);
  }
  function startTick() {
    cancelAnimationFrame(rafId);
    rafId = requestAnimationFrame(tick);
  }

  /* ---------------- 歌词 ---------------- */

  async function loadLyrics(item) {
    if (!state.disc || !item) {
      setLyrics('');
      return;
    }
    if (MOCK) {
      setLyrics(`[00:00.00]夜色落在转动的光盘上
[00:16.00]每一道细纹都在轻轻呼吸
[00:32.00]把旧时光擦亮
[00:48.00]让声音慢慢浮起来
[01:04.00]像一封没有寄出的信
[01:20.00]在耳边重新展开
[01:36.00]光驱低声旋转
[01:52.00]而我们终于安静
[02:08.00]听见从前
[02:24.00]也听见此刻`);
      return;
    }

    const drive = encodeURIComponent(state.disc.letter);
    const query = item.kind === 'cdda'
      ? `drive=${drive}&track=${item.track}`
      : `drive=${drive}&path=${encodeURIComponent(item.path)}`;
    try {
      const res = await get('/api/lyrics?' + query);
      setLyrics(res.lrc || '');
    } catch {
      setLyrics('');
    }
  }

  function setLyrics(text) {
    const container = $('lyrics-lines');
    container.innerHTML = '';
    state.lrcLines = [];
    state.lrcIndex = -1;
    container.style.transform = 'translateY(0)';

    const parsed = parseLrc(text || '');
    if (!parsed.length) {
      $('lyrics-idle').hidden = false;
      return;
    }

    $('lyrics-idle').hidden = true;
    parsed.forEach((line) => {
      const el = document.createElement('div');
      el.className = 'line';
      el.textContent = line.text;
      container.appendChild(el);
    });
    state.lrcLines = parsed;
    updateLyrics(MOCK ? state.mockTime : (audio.currentTime || 0));
  }

  function parseLrc(text) {
    const result = [];
    const lines = text.split(/\r?\n/);
    const stamp = /\[(\d{1,2}):(\d{1,2})(?:[.:](\d{1,3}))?\]/g;

    lines.forEach((raw) => {
      const times = [];
      let match;
      stamp.lastIndex = 0;
      while ((match = stamp.exec(raw)) !== null) {
        const min = parseInt(match[1], 10);
        const sec = parseInt(match[2], 10);
        const frac = match[3] ? parseInt(match[3].padEnd(3, '0'), 10) / 1000 : 0;
        times.push(min * 60 + sec + frac);
      }
      const content = raw.replace(stamp, '').trim();
      if (!content) return;
      if (!times.length) result.push({ time: -1, text: content });
      else times.forEach((time) => result.push({ time, text: content }));
    });

    return result.filter((line) => line.time >= 0).sort((a, b) => a.time - b.time);
  }

  function updateLyrics(current) {
    if (!state.lrcLines.length) return;
    let index = -1;
    for (let i = 0; i < state.lrcLines.length; i++) {
      if (state.lrcLines[i].time <= current + 0.12) index = i;
      else break;
    }
    if (index === state.lrcIndex) return;
    state.lrcIndex = index;

    const container = $('lyrics-lines');
    const items = container.children;
    for (let i = 0; i < items.length; i++) {
      items[i].classList.toggle('active', i === index);
      items[i].classList.toggle('near', Math.abs(i - index) === 1);
    }

    if (index >= 0 && items[index]) {
      const el = items[index];
      const offset = el.offsetTop + el.offsetHeight / 2;
      container.style.transform = `translateY(${-offset}px)`;
    }
  }

  /* ---------------- 频谱 ---------------- */

  let audioCtx = null;
  let analyser = null;
  let freqData = null;
  let vizRaf = 0;
  let accent = '#f4b39c';

  function ensureAnalyser() {
    if (state.settings.performanceMode || MOCK) return null;
    if (!audioCtx) {
      try {
        audioCtx = new (window.AudioContext || window.webkitAudioContext)();
        const source = audioCtx.createMediaElementSource(audio);
        source.connect(audioCtx.destination);
        analyser = audioCtx.createAnalyser();
        analyser.fftSize = 256;
        analyser.smoothingTimeConstant = 0.82;
        source.connect(analyser);
        freqData = new Uint8Array(analyser.frequencyBinCount);
      } catch {
        audioCtx = null;
        return null;
      }
    }
    if (audioCtx.state === 'suspended') audioCtx.resume().catch(() => {});
    return analyser;
  }

  function startVisualizer() {
    if (state.settings.performanceMode || !state.settings.visualizerEnabled) return;
    ensureAnalyser();
    cancelAnimationFrame(vizRaf);
    accent = getComputedStyle(document.body).getPropertyValue('--a1').trim() || '#f4b39c';
    drawViz();
  }

  function stopVisualizer() {
    cancelAnimationFrame(vizRaf);
    vizRaf = 0;
    const canvas = $('viz');
    const ctx = canvas.getContext('2d');
    ctx.clearRect(0, 0, canvas.width, canvas.height);
  }

  function drawViz() {
    if (!state.settings.visualizerEnabled || state.settings.performanceMode || !state.playing) return;
    const canvas = $('viz');
    if (!canvas.offsetWidth) return;
    const dpr = Math.min(window.devicePixelRatio || 1, 1.5);
    const width = canvas.clientWidth;
    const height = canvas.clientHeight;
    if (canvas.width !== Math.round(width * dpr) || canvas.height !== Math.round(height * dpr)) {
      canvas.width = Math.round(width * dpr);
      canvas.height = Math.round(height * dpr);
    }
    const ctx = canvas.getContext('2d');
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.clearRect(0, 0, width, height);

    if (analyser) analyser.getByteFrequencyData(freqData);
    const time = performance.now() / 1000;
    const bars = 56;
    const gap = 3;
    const barWidth = (width - gap * (bars - 1)) / bars;
    ctx.fillStyle = accent;
    ctx.globalAlpha = 0.55;

    for (let i = 0; i < bars; i++) {
      let value;
      if (analyser) {
        const sourceIndex = Math.floor(i * (freqData.length * 0.62) / bars) + 1;
        value = freqData[sourceIndex] / 255;
      } else {
        // 无可用分析器（或演示模式）时使用柔和的合成波形，保留原频谱观感
        const wave = Math.sin(time * 2.1 + i * 0.34) * 0.5
          + Math.sin(time * 0.83 + i * 0.12) * 0.28
          + Math.sin(time * 3.2 + i * 0.61) * 0.12;
        value = Math.max(0.05, Math.min(1, 0.34 + wave * 0.36));
      }

      const barHeight = Math.max(2, value * height * 0.9);
      const x = i * (barWidth + gap);
      const y = height - barHeight;
      const r = Math.min(barWidth / 2, 2.5);
      ctx.beginPath();
      ctx.moveTo(x, y + r);
      ctx.arcTo(x, y, x + r, y, r);
      ctx.lineTo(x + barWidth - r, y);
      ctx.arcTo(x + barWidth, y, x + barWidth, y + r, r);
      ctx.lineTo(x + barWidth, height);
      ctx.lineTo(x, height);
      ctx.closePath();
      ctx.fill();
    }
    ctx.globalAlpha = 1;
    vizRaf = requestAnimationFrame(drawViz);
  }

  /* ---------------- 模式 / 面板 ---------------- */

  async function setMode(mode) {
    closeSheet();
    if (!state.disc) {
      state.settings.speedMode = mode;
      if (!MOCK) {
        try { await post('/api/speed', { mode }); } catch { /* 忽略 */ }
      }
      updateModeUi(null);
      syncSettingsUi();
      return;
    }
    try {
      if (mode === 'preload' && !MOCK) {
        state.pendingSeek = audio.currentTime || 0;
        audio.pause();
      }
      const res = MOCK
        ? { ok: true, message: mode === 'preload' ? t('preload.building', { percent: 0 }) : t('mode.standard') }
        : await post('/api/speed', { drive: state.disc.letter, mode });
      state.settings.speedMode = mode;
      updateModeUi({ state: mode === 'preload' ? 'building' : 'none', progress: 0 }, null);
      updateDiscChips(state.drives.find((d) => d.letter === (state.disc && state.disc.letter)));
      syncSettingsUi();
      showToast(t('toast.mode'), serverText(res.message, t('mode.' + mode)));
    } catch (err) {
      showToast(t('toast.modeFail'), err.message);
    }
  }

  function reloadFromCache() {
    const item = state.queue[state.index];
    if (!item || MOCK) return;
    const resume = state.pendingSeek != null ? state.pendingSeek : (audio.currentTime || 0);
    state.pendingSeek = null;
    state.pendingSeekTo = resume;
    audio.src = sourceFor(item);
    audio.load();
    if (state.playing) audio.play().catch(() => {});
  }

  function openSheet(id) {
    closeSheet();
    const sheet = $(id);
    $('scrim').hidden = false;
    requestAnimationFrame(() => {
      $('scrim').classList.add('open');
      sheet.classList.add('open');
      sheet.setAttribute('aria-hidden', 'false');
    });
  }

  function closeSheet() {
    const scrim = $('scrim');
    scrim.classList.remove('open');
    document.querySelectorAll('.sheet').forEach((sheet) => {
      sheet.classList.remove('open');
      sheet.setAttribute('aria-hidden', 'true');
    });
    setTimeout(() => { scrim.hidden = true; }, 320);
  }

  function showToast(title, sub, options) {
    const toast = $('toast');
    $('toast-title').textContent = title;
    $('toast-sub').textContent = sub || '';
    const action = $('toast-action');
    const opts = options || {};
    action.hidden = !opts.action;
    if (opts.action) action.textContent = opts.action;
    state.toastAction = opts.actionType || 'play';
    toast.hidden = false;
    requestAnimationFrame(() => toast.classList.add('open'));
    clearTimeout(state.toastTimer);
    state.toastTimer = setTimeout(() => {
      toast.classList.remove('open');
      setTimeout(() => { toast.hidden = true; }, 350);
    }, opts.duration || 4200);
  }

  /* ---------------- 交互 ---------------- */

  function winControl(action, extra) {
    if (bridge) bridge.postMessage(Object.assign({ type: 'win', action }, extra || {}));
  }

  function bindWindowControls() {
    document.querySelectorAll('[data-win]').forEach((btn) => {
      btn.addEventListener('click', () => winControl(btn.dataset.win));
    });

    const bar = $('titlebar');
    bar.addEventListener('mousedown', (event) => {
      if (event.button !== 0) return;
      if (event.target.closest('button, a, input, select')) return;
      event.preventDefault();
      winControl('drag');
    });
    bar.addEventListener('dblclick', (event) => {
      if (event.target.closest('button')) return;
      winControl('maximize');
    });
  }

  function bindProgress() {
    const bar = $('progress');
    let dragging = false;

    const seek = (clientX) => {
      if (!state.queue.length) return;
      const rect = bar.getBoundingClientRect();
      const ratio = Math.min(1, Math.max(0, (clientX - rect.left) / rect.width));
      const duration = currentDuration();
      if (MOCK) {
        state.mockTime = ratio * duration;
        updateProgress();
        return;
      }
      if (duration) audio.currentTime = ratio * duration;
      // 实验性：拖动时让歌词实时跳到当前时间段
      if (duration && state.settings.seekLyricsPreview) updateLyrics(ratio * duration);
      updateProgress();
    };

    bar.addEventListener('pointerdown', (event) => {
      dragging = true;
      bar.classList.add('dragging');
      bar.setPointerCapture(event.pointerId);
      seek(event.clientX);
    });
    bar.addEventListener('pointermove', (event) => { if (dragging) seek(event.clientX); });
    bar.addEventListener('pointerup', (event) => {
      dragging = false;
      bar.classList.remove('dragging');
      try { bar.releasePointerCapture(event.pointerId); } catch { /* 忽略 */ }
    });
  }

  function bindSettingsNav() {
    const nav = $('settings-nav');
    const page = $('settings-page');
    if (!nav || !page) return;

    nav.addEventListener('click', (event) => {
      const btn = event.target.closest('button[data-target]');
      if (!btn) return;
      const target = $(btn.dataset.target);
      if (target) target.scrollIntoView({ behavior: 'smooth', block: 'start' });
      nav.querySelectorAll('button').forEach((item) => item.classList.toggle('active', item === btn));
    });

    page.addEventListener('scroll', () => {
      const sections = Array.from(document.querySelectorAll('.settings-grid .s-card[id]'));
      if (!sections.length) return;
      const threshold = page.getBoundingClientRect().top + 92;
      let current = sections[0];
      for (const section of sections) {
        if (section.getBoundingClientRect().top <= threshold) current = section;
      }
      nav.querySelectorAll('button').forEach((item) => {
        item.classList.toggle('active', item.dataset.target === current.id);
      });
    }, { passive: true });
  }

  function bindEvents() {
    bindWindowControls();
    bindSettingsNav();

    $('btn-play').addEventListener('click', togglePlay);
    $('btn-hero-play').addEventListener('click', (event) => {
      event.stopPropagation();
      togglePlay();
    });
    $('toast-action').addEventListener('click', () => {
      if (state.toastAction === 'logs') { openLogs(); return; }
      if (state.toastAction === 'queue') { setDrawer(true); return; }
      if (state.index < 0) playIndex(0); else togglePlay();
    });
    $('btn-next').addEventListener('click', nextTrack);
    $('btn-prev').addEventListener('click', prevTrack);

    $('btn-queue').addEventListener('click', toggleDrawer);
    $('btn-queue-bar').addEventListener('click', toggleDrawer);
    $('btn-queue-close').addEventListener('click', () => setDrawer(false));

    $('mode-pill').addEventListener('click', () => openSheet('mode-sheet'));
    $('chip-mode').addEventListener('click', () => openSheet('mode-sheet'));
    $('btn-settings').addEventListener('click', openSettings);
    $('btn-settings-back').addEventListener('click', closeSettings);
    $('btn-fullscreen').addEventListener('click', toggleFullscreen);
    $('btn-exit-fullscreen').addEventListener('click', toggleFullscreen);
    $('scrim').addEventListener('click', closeSheet);
    document.querySelectorAll('.sheet-close').forEach((btn) => btn.addEventListener('click', closeSheet));
    document.querySelectorAll('.mode-option').forEach((option) => {
      option.addEventListener('click', () => setMode(option.dataset.mode));
    });

    document.querySelectorAll('#palette-picker .swatch').forEach((btn) => {
      btn.addEventListener('click', () => {
        saveSettings({ palette: Number(btn.dataset.palette), customAccent: false });
      });
    });
    document.querySelectorAll('#theme-mode button').forEach((btn) => {
      btn.addEventListener('click', () => {
        saveSettings({ theme: btn.dataset.value });
        applyAppearance();
        syncSettingsUi();
      });
    });
    document.querySelectorAll('#cover-mode button').forEach((btn) => {
      btn.addEventListener('click', () => {
        saveSettings({ coverMode: btn.dataset.value });
        updateCover(state.queue[state.index]);
      });
    });
    document.querySelectorAll('#lyrics-size button').forEach((btn) => {
      btn.addEventListener('click', () => {
        saveSettings({ lyricsScale: Number(btn.dataset.value) });
        state.lrcIndex = -1;
        updateLyrics(MOCK ? state.mockTime : (audio.currentTime || 0));
      });
    });
    document.querySelectorAll('#default-speed button').forEach((btn) => {
      btn.addEventListener('click', () => setMode(btn.dataset.value));
    });
    document.querySelectorAll('#loop-mode button').forEach((btn) => {
      btn.addEventListener('click', () => saveSettings({ loopMode: btn.dataset.value }));
    });
    $('switch-motion').addEventListener('click', () => {
      saveSettings({ backgroundMotion: !state.settings.backgroundMotion });
    });
    $('switch-viz').addEventListener('click', () => {
      const next = !state.settings.visualizerEnabled;
      saveSettings({ visualizerEnabled: next });
      if (!next) stopVisualizer();
      else if (state.playing) startVisualizer();
    });
    $('switch-autoprecache').addEventListener('click', () => {
      saveSettings({ autoPrecache: !state.settings.autoPrecache });
      showToast(state.settings.autoPrecache ? t('toast.precacheOn') : t('toast.precacheOff'), t('toast.precacheHint'));
    });
    $('switch-seek-preview').addEventListener('click', () => {
      saveSettings({ seekLyricsPreview: !state.settings.seekLyricsPreview });
    });
    $('switch-rich-motion').addEventListener('click', () => {
      saveSettings({ richMotion: !state.settings.richMotion });
    });
    document.querySelectorAll('#language-mode button').forEach((btn) => {
      btn.addEventListener('click', () => setLanguage(btn.dataset.value, true));
    });

    $('switch-custom-accent').addEventListener('click', () => {
      saveSettings({ customAccent: !state.settings.customAccent });
      syncSettingsUi();
    });
    $('accent-color-a').addEventListener('input', (event) => {
      $('accent-a').value = event.target.value.toUpperCase();
      saveSettings({ accentA: event.target.value.toUpperCase() });
    });
    $('accent-color-b').addEventListener('input', (event) => {
      $('accent-b').value = event.target.value.toUpperCase();
      saveSettings({ accentB: event.target.value.toUpperCase() });
    });
    ['accent-a', 'accent-b'].forEach((id) => {
      $(id).addEventListener('input', (event) => {
        const value = event.target.value.trim();
        const valid = isHexColor(value);
        event.target.classList.toggle('invalid', !valid && value.length >= 4);
        if (!valid) return;
        const normalized = value.toUpperCase();
        $(id === 'accent-a' ? 'accent-color-a' : 'accent-color-b').value = normalized.toLowerCase();
        saveSettings(id === 'accent-a' ? { accentA: normalized } : { accentB: normalized });
      });
      $(id).addEventListener('blur', () => { syncSettingsUi(); });
    });
    $('accent-strength').addEventListener('input', (event) => {
      const value = Number(event.target.value) / 100;
      $('accent-strength-value').textContent = event.target.value + '%';
      saveSettings({ accentStrength: value });
    });

    $('settings-volume').addEventListener('input', (event) => {
      const value = Number(event.target.value) / 100;
      audio.volume = value;
      state.settings.volume = value;
      $('volume').value = event.target.value;
      $('volume').style.setProperty('--vol', (value * 100) + '%');
      saveSettings({ volume: value });
    });

    $('switch-autoplay').addEventListener('click', async () => {
      const next = !state.autoplay;
      try {
        const res = MOCK ? { ok: true, autoplay: next, message: t('toast.demo') }
          : await post('/api/autoplay', { enable: next });
        state.autoplay = !!res.autoplay;
        $('switch-autoplay').setAttribute('aria-checked', String(state.autoplay));
        showToast(state.autoplay ? t('toast.autoplayOn') : t('toast.autoplayOff'), serverText(res.message));
      } catch (err) {
        showToast(t('toast.settingFail'), err.message);
      }
    });

    $('switch-perf').addEventListener('click', async () => {
      const next = !state.settings.performanceMode;
      saveSettings({ performanceMode: next });
      if (next) stopVisualizer();
      else if (state.playing) startVisualizer();
      try { if (!MOCK) await post('/api/settings', { performanceMode: next }); } catch { /* 忽略 */ }
    });

    $('btn-clear-cache').addEventListener('click', async () => {
      try {
        if (!MOCK) await post('/api/cache/clear', { all: true });
        $('cache-size').textContent = '0 MB';
        $('chip-cache').hidden = true;
        showToast(t('toast.cacheCleared'), t('toast.cacheClearedSub'));
      } catch (err) {
        showToast(t('toast.settingFail'), err.message);
      }
    });

    $('btn-open-logs').addEventListener('click', openLogs);
    $('btn-open-logs-about').addEventListener('click', openLogs);
    $('btn-github').addEventListener('click', openGithub);
    $('btn-register-autoplay').addEventListener('click', async () => {
      try {
        const res = MOCK ? { ok: true, autoplay: true, message: t('toast.demo') }
          : await post('/api/autoplay', { enable: true });
        state.autoplay = !!res.autoplay;
        $('switch-autoplay').setAttribute('aria-checked', String(state.autoplay));
        showToast(res.ok ? t('toast.registerOk') : t('toast.registerFail'),
          serverText(res.message, state.autoplay ? t('toast.registerHint') : ''));
      } catch (err) {
        showToast(t('toast.registerFail'), err.message);
      }
    });
    $('btn-eject').addEventListener('click', eject);
    $('btn-autoplay').addEventListener('click', async () => {
      if (MOCK) { showToast(t('toast.demo'), t('toast.demoAutoplay')); return; }
      try {
        const res = await post('/api/autoplay', { enable: true });
        state.autoplay = !!res.autoplay;
        $('switch-autoplay').setAttribute('aria-checked', String(state.autoplay));
        showToast(state.autoplay ? t('toast.autoplayOn') : t('toast.registerFail'), serverText(res.message));
      } catch (err) {
        showToast(t('toast.settingFail'), err.message);
      }
    });
    $('btn-rescan').addEventListener('click', () => {
      clearTimeout(state.pollTimer);
      poll();
    });

    $('volume').addEventListener('input', (event) => {
      const value = Number(event.target.value) / 100;
      audio.volume = value;
      state.settings.volume = value;
      $('volume').style.setProperty('--vol', (value * 100) + '%');
      $('settings-volume').value = Math.round(value * 100);
      if (!MOCK) post('/api/settings', { volume: value }).catch(() => {});
    });

    bindProgress();

    audio.addEventListener('play', () => { setPlayingState(true); startTick(); });
    audio.addEventListener('pause', () => setPlayingState(false));
    audio.addEventListener('timeupdate', updateProgress);
    audio.addEventListener('ended', () => {
      if (state.settings.loopMode === 'one') {
        audio.currentTime = 0;
        audio.play().catch(() => {});
        return;
      }
      if (state.settings.loopMode === 'off') {
        setPlayingState(false);
        return;
      }
      nextTrack();
    });
    audio.addEventListener('loadedmetadata', () => {
      if (state.pendingSeekTo != null) {
        audio.currentTime = state.pendingSeekTo;
        state.pendingSeekTo = null;
      }
      updateProgress();
    });
    audio.addEventListener('error', () => {
      if (!audio.src) return;
      setPlayingState(false);
      showToast(t('toast.audioFail'), t('toast.audioFailSub'), {
        action: t('toast.logs'),
        actionType: 'logs',
        duration: 9000
      });
    });

    document.addEventListener('keydown', (event) => {
      if (event.target.tagName === 'INPUT') return;
      if (event.code === 'Space') { event.preventDefault(); togglePlay(); }
      else if (event.code === 'ArrowRight' && !MOCK) { audio.currentTime = Math.min(currentDuration(), audio.currentTime + 5); }
      else if (event.code === 'ArrowLeft' && !MOCK) { audio.currentTime = Math.max(0, audio.currentTime - 5); }
      else if (event.code === 'ArrowUp') { $('volume').value = Math.min(100, Number($('volume').value) + 5); $('volume').dispatchEvent(new Event('input')); }
      else if (event.code === 'ArrowDown') { $('volume').value = Math.max(0, Number($('volume').value) - 5); $('volume').dispatchEvent(new Event('input')); }
      else if (event.key === 'q' || event.key === 'Q') { toggleDrawer(); }
      else if (event.key === 'F11') { event.preventDefault(); toggleFullscreen(); }
      else if (event.key === 'Escape') {
        if (state.fullscreen) { toggleFullscreen(); return; }
        if (document.body.classList.contains('settings-open')) { closeSettings(); return; }
        closeSheet();
        setDrawer(false);
      }
    });

    if (bridge) {
      bridge.addEventListener('message', (event) => {
        const message = event.data;
        if (!message) return;
        if (message.type === 'fullscreen') {
          setFullscreenUi(!!message.value);
          return;
        }
        if (message.type !== 'disc-inserted') return;
        state.pendingAutoPlay = true;
        clearTimeout(state.pollTimer);
        poll();
      });
    }

    window.addEventListener('resize', () => { if (state.playing) startVisualizer(); });
  }

  async function openGithub() {
    if (MOCK) { showToast(t('toast.github'), 'Tilllimage · github.com/Tilllimage'); return; }
    try {
      const res = await post('/api/open-url', { url: 'https://github.com/Tilllimage' });
      if (!res.ok) showToast(t('toast.openFail'), res.message || 'github.com/Tilllimage');
    } catch (err) {
      showToast(t('toast.openFail'), err.message);
    }
  }

  async function openLogs() {
    if (MOCK) { showToast(t('toast.demo'), t('toast.demoLogs')); return; }
    try {
      const res = await post('/api/diagnostics/open', {});
      showToast(res.ok ? t('toast.logsOpened') : t('toast.openFail'), res.logDir || res.message || '');
    } catch (err) {
      showToast(t('toast.openFail'), err.message);
    }
  }

  async function eject() {
    if (!state.disc) return;
    if (MOCK) { showToast(t('toast.demo'), t('toast.demoEject')); return; }
    try {
      const res = await post('/api/eject', { drive: state.disc.letter });
      showToast(res.ok ? t('toast.ejectOk') : t('toast.ejectFail'), serverText(res.message));
      closeSheet();
    } catch (err) {
      showToast(t('toast.ejectFail'), err.message);
    }
  }

  function setLanguage(value, persist) {
    const next = value === 'en' ? 'en' : 'zh';
    state.settings.language = next;
    lang = next;
    if (persist) saveSettings({ language: next });
    applyLanguage();
  }

  function updateMediaSession() {
    if (!('mediaSession' in navigator)) return;
    const item = state.queue[state.index];
    if (!item) return;
    try {
      navigator.mediaSession.metadata = new MediaMetadata({
        title: item.title,
        artist: state.disc ? (state.disc.volumeLabel || '碟漾 DiscRipple') : '碟漾 DiscRipple',
        album: state.disc ? (state.disc.volumeLabel || t('disc.untitled')) : ''
      });
      navigator.mediaSession.playbackState = state.playing ? 'playing' : 'paused';
      navigator.mediaSession.setActionHandler('play', togglePlay);
      navigator.mediaSession.setActionHandler('pause', togglePlay);
      navigator.mediaSession.setActionHandler('previoustrack', prevTrack);
      navigator.mediaSession.setActionHandler('nexttrack', nextTrack);
    } catch { /* 忽略 */ }
  }

  function formatBytes(bytes) {
    if (!bytes) return '0 MB';
    const mb = bytes / (1024 * 1024);
    return mb >= 1024 ? (mb / 1024).toFixed(1) + ' GB' : Math.round(mb) + ' MB';
  }

  /* ---------------- 首次启动向导 ---------------- */

  const OOBE_TOTAL = 7;

  function showOobe() {
    if (state.oobeVisible) return;
    state.oobeVisible = true;
    state.oobeStep = 0;
    state.oobeAutoplay = true;
    state.oobePerf = !state.settings.performanceMode;
    const oobe = $('oobe');
    oobe.hidden = false;
    oobe.setAttribute('aria-hidden', 'false');
    updateOobe();
    requestAnimationFrame(() => oobe.classList.add('open'));
  }

  function updateOobe() {
    const oobe = $('oobe');
    if (!oobe || !state.oobeVisible) return;
    document.querySelectorAll('.oobe-step').forEach((step) => {
      step.classList.toggle('active', Number(step.dataset.step) === state.oobeStep);
    });

    const dots = $('oobe-dots');
    dots.innerHTML = '';
    for (let i = 0; i < OOBE_TOTAL; i++) {
      const dot = document.createElement('span');
      dot.className = 'oobe-dot' + (i === state.oobeStep ? ' active' : '');
      dots.appendChild(dot);
    }
    $('oobe-counter').textContent = t('oobe.step', { n: state.oobeStep + 1, m: OOBE_TOTAL });
    $('oobe-back').style.visibility = state.oobeStep === 0 ? 'hidden' : 'visible';
    $('oobe-next').textContent = state.oobeStep === OOBE_TOTAL - 1 ? t('oobe.finish') : t('oobe.next');

    document.querySelectorAll('#oobe-language .oobe-choice').forEach((btn) => {
      btn.classList.toggle('active', btn.dataset.lang === lang);
    });
    document.querySelectorAll('#oobe-theme button').forEach((btn) => {
      btn.classList.toggle('active', btn.dataset.value === state.settings.theme);
    });
    document.querySelectorAll('#oobe-palette .swatch').forEach((btn) => {
      btn.classList.toggle('active', Number(btn.dataset.palette) === state.settings.palette);
    });
    document.querySelectorAll('#oobe-autoplay .oobe-choice').forEach((btn) => {
      btn.classList.toggle('active', (btn.dataset.autoplay === '1') === !!state.oobeAutoplay);
    });
    document.querySelectorAll('#oobe-speed .oobe-choice').forEach((btn) => {
      btn.classList.toggle('active', btn.dataset.speed === state.settings.speedMode);
    });
    document.querySelectorAll('#oobe-perf .oobe-choice').forEach((btn) => {
      btn.classList.toggle('active', (btn.dataset.perf === '1') === !!state.oobePerf);
    });
  }

  function hideOobe() {
    const oobe = $('oobe');
    oobe.classList.remove('open');
    oobe.setAttribute('aria-hidden', 'true');
    state.oobeVisible = false;
    setTimeout(() => {
      if (!state.oobeVisible) oobe.hidden = true;
    }, 420);
  }

  async function finishOobe() {
    const perf = !!state.oobePerf;
    state.oobeCompleted = true;
    state.settings.performanceMode = !perf;
    state.settings.visualizerEnabled = perf;
    state.settings.backgroundMotion = perf;
    state.settings.richMotion = perf;
    state.settings.seekLyricsPreview = perf;
    if (!perf) stopVisualizer();
    applyAppearance();
    syncSettingsUi();

    if (!MOCK) {
      try {
        await post('/api/settings', {
          oobeCompleted: true,
          language: state.settings.language,
          theme: state.settings.theme,
          palette: state.settings.palette,
          customAccent: false,
          performanceMode: !perf,
          visualizerEnabled: perf,
          backgroundMotion: perf,
          richMotion: perf,
          seekLyricsPreview: perf
        });
        await post('/api/speed', { mode: state.settings.speedMode });
        await post('/api/autoplay', { enable: !!state.oobeAutoplay });
      } catch {
        // 设置保存失败不阻塞向导
      }
    }
    hideOobe();
  }

  function bindOobe() {
    $('oobe-next').addEventListener('click', () => {
      if (state.oobeStep >= OOBE_TOTAL - 1) {
        finishOobe();
        return;
      }
      state.oobeStep++;
      updateOobe();
    });
    $('oobe-back').addEventListener('click', () => {
      if (state.oobeStep > 0) {
        state.oobeStep--;
        updateOobe();
      }
    });
    $('oobe-language').addEventListener('click', (event) => {
      const btn = event.target.closest('[data-lang]');
      if (!btn) return;
      setLanguage(btn.dataset.lang, false);
      updateOobe();
    });
    $('oobe-theme').addEventListener('click', (event) => {
      const btn = event.target.closest('button[data-value]');
      if (!btn) return;
      state.settings.theme = btn.dataset.value;
      applyAppearance();
      updateOobe();
    });
    $('oobe-palette').addEventListener('click', (event) => {
      const btn = event.target.closest('[data-palette]');
      if (!btn) return;
      state.settings.palette = Number(btn.dataset.palette);
      state.settings.customAccent = false;
      applyAppearance();
      updateOobe();
    });
    $('oobe-autoplay').addEventListener('click', (event) => {
      const btn = event.target.closest('[data-autoplay]');
      if (!btn) return;
      state.oobeAutoplay = btn.dataset.autoplay === '1';
      updateOobe();
    });
    $('oobe-speed').addEventListener('click', (event) => {
      const btn = event.target.closest('[data-speed]');
      if (!btn) return;
      state.settings.speedMode = btn.dataset.speed;
      updateOobe();
    });
    $('oobe-perf').addEventListener('click', (event) => {
      const btn = event.target.closest('[data-perf]');
      if (!btn) return;
      state.oobePerf = btn.dataset.perf === '1';
      updateOobe();
    });
  }

  function init() {
    bindEvents();
    bindOobe();
    applyLanguage();
    audio.volume = state.settings.volume;
    $('volume').value = Math.round(state.settings.volume * 100);
    $('volume').style.setProperty('--vol', (state.settings.volume * 100) + '%');

    if (MOCK) {
      document.body.classList.add('palette-0');
      applyState(mockState());
      loadDisc('D:');
      if (state.forceOobe) {
        state.forceOobe = false;
        showOobe();
      }
      return;
    }
    poll();
  }

  init();
})();
