export interface InstallGuide {
  gameSlug: string;
  gameName: string;
  recommendedManager: string;
  targetFolder: string;
  stepsTr: string[];
  stepsEn: string[];
  notesTr: string;
  notesEn: string;
}

export const INSTALL_GUIDES: Readonly<Record<string, InstallGuide>> = {
  'skyrim-se': {
    gameSlug: 'skyrim-se',
    gameName: 'Skyrim Special Edition',
    recommendedManager: 'Mod Organizer 2 / Vortex',
    targetFolder: '<Skyrim SE>/Data/',
    stepsTr: [
      'SKSE64 (Skyrim Script Extender) sürümünüzün oyun sürümüyle eşleştiğini doğrulayın.',
      'İndirilen arşivi doğrudan Mod Organizer 2 veya Vortex ile ekleyin ya da manuel olarak Data/ klasörüne çıkarın.',
      'Plugin (.esp/.esm/.esl) yükleme sırasını LOOT ile düzenleyin.',
      'Oyunu SKSE launcher üzerinden başlatın.',
    ],
    stepsEn: [
      'Verify your SKSE64 build matches your Skyrim Special Edition executable version.',
      'Install the archive via Mod Organizer 2 or Vortex, or extract manually into Data/.',
      'Sort plugin (.esp/.esm/.esl) load order using LOOT.',
      'Launch the game through SKSE.',
    ],
    notesTr: 'Kayıt dosyası güvenliği için mevcut save yedeği almayı unutmayın.',
    notesEn: 'Back up your save files before adding or removing scripted plugins.',
  },
  'cyberpunk-2077': {
    gameSlug: 'cyberpunk-2077',
    gameName: 'Cyberpunk 2077',
    recommendedManager: 'Vortex / REDmod',
    targetFolder: '<Cyberpunk 2077>/archive/pc/mod/',
    stepsTr: [
      'Gerekliyse Cyber Engine Tweaks, ArchiveXL ve TweakXL paketlerini kurun.',
      'Arşiv içeriğini Cyberpunk 2077 ana klasörüne çıkarın (.archive dosyaları archive/pc/mod/ altında olmalı).',
      'REDmod kullanıyorsanız REDlauncher üzerinden mod desteğini etkinleştirin.',
      'Oyunu başlatıp CET konsolunda hata olmadığını kontrol edin.',
    ],
    stepsEn: [
      'Install core frameworks (Cyber Engine Tweaks, ArchiveXL, TweakXL) if required.',
      'Extract the archive into the Cyberpunk 2077 root directory (.archive files go into archive/pc/mod/).',
      'Enable REDmod support in REDlauncher when installing REDmod packages.',
      'Launch the game and confirm there are no CET console errors.',
    ],
    notesTr: 'Büyük yamalardan sonra eski r6/cache/ dosyalarını temizlemek çökme riskini azaltır.',
    notesEn: 'Clearing r6/cache/ after major game patches helps prevent crashes.',
  },
  'baldurs-gate-3': {
    gameSlug: 'baldurs-gate-3',
    gameName: "Baldur's Gate 3",
    recommendedManager: 'BG3 Mod Manager (BG3MM)',
    targetFolder: '%LOCALAPPDATA%/Larian Studios/Baldur\'s Gate 3/Mods/',
    stepsTr: [
      'BG3 Mod Manager uygulamasını açın ve gerekliyse Script Extender kurulumunu tamamlayın.',
      'İndirilen .pak dosyasını File -> Import Mod ile içeri aktarın veya Mods klasörüne kopyalayın.',
      'Modu Inactive listesinden Active Mods tarafına sürükleyin ve Save Load Order yapın.',
      'Export Order to Game seçeneğiyle yükleme sırasını oyuna aktarın.',
    ],
    stepsEn: [
      'Open BG3 Mod Manager and install Script Extender if required.',
      'Import the .pak file via File -> Import Mod or copy it into the Mods directory.',
      'Drag the mod from Inactive to Active Mods and click Save Load Order.',
      'Click Export Order to Game before launching.',
    ],
    notesTr: 'Çok oyunculu oturumlarda tüm oyuncular aynı mod sürümünü kullanmalıdır.',
    notesEn: 'All players in co-op sessions must run identical mod versions and load order.',
  },
  'elden-ring': {
    gameSlug: 'elden-ring',
    gameName: 'Elden Ring',
    recommendedManager: 'Mod Engine 2',
    targetFolder: '<ModEngine2>/mod/',
    stepsTr: [
      'Çevrimdışı moda geçin ve Easy Anti-Cheat (EAC) korumasını devre dışı bırakın.',
      'Arşiv dosyalarını Mod Engine 2 altındaki mod/ klasörüne çıkarın.',
      'config_eldenring.toml dosyasının doğru mod klasörünü işaret ettiğini kontrol edin.',
      'launchmod_eldenring.bat dosyasıyla oyunu çevrimdışı başlatın.',
    ],
    stepsEn: [
      'Switch to offline play and disable Easy Anti-Cheat (EAC).',
      'Extract the archive contents into your Mod Engine 2 mod/ directory.',
      'Confirm config_eldenring.toml points to the active mod folder.',
      'Launch the game offline using launchmod_eldenring.bat.',
    ],
    notesTr: 'Modlu kayıtlarla çevrimiçi sunuculara bağlanmak ban riskine yol açar.',
    notesEn: 'Never connect to online servers with modified files or saves.',
  },
  'witcher-3': {
    gameSlug: 'witcher-3',
    gameName: 'The Witcher 3: Wild Hunt',
    recommendedManager: 'The Witcher 3 Mod Manager / Vortex',
    targetFolder: '<The Witcher 3>/mods/',
    stepsTr: [
      'Next-Gen (4.0+) veya Classic sürüm uyumunu kontrol edin.',
      'mod* ile başlayan klasörü oyun dizinindeki mods/ klasörüne kopyalayın.',
      'DLC dosyaları varsa dlc/ klasörüne taşıyın.',
      'Birden fazla script modu için Script Merger çalıştırıp çakışmaları birleştirin.',
    ],
    stepsEn: [
      'Confirm whether the mod targets Next-Gen (4.0+) or Classic.',
      'Copy the mod* folder into <The Witcher 3>/mods/.',
      'Place any included DLC folders into <The Witcher 3>/dlc/.',
      'Run Script Merger whenever multiple script mods are installed.',
    ],
    notesTr: 'İlk açılışta script derlemesi birkaç saniye sürebilir.',
    notesEn: 'Initial script compilation may take a few seconds on launch.',
  },
  minecraft: {
    gameSlug: 'minecraft',
    gameName: 'Minecraft',
    recommendedManager: 'Modrinth App / Prism Launcher / CurseForge',
    targetFolder: '%APPDATA%/.minecraft/mods/',
    stepsTr: [
      'Modun gerektirdiği yükleyiciyi (Fabric, Forge veya NeoForge) ve doğru oyun sürümünü seçin.',
      'Gerekli API kütüphanelerini (Fabric API vb.) aynı sürüme göre indirin.',
      'İndirilen .jar dosyasını .minecraft/mods/ klasörüne yerleştirin.',
      'Launcher üzerinden ilgili modloader profiliyle oyunu başlatın.',
    ],
    stepsEn: [
      'Install the required mod loader (Fabric, Forge, or NeoForge) for the target game version.',
      'Download matching dependency libraries such as Fabric API.',
      'Drop the .jar file into .minecraft/mods/.',
      'Launch the game using the corresponding mod loader profile.',
    ],
    notesTr: 'Sunucu modlarını istemciye eklemeden önce client/server etiketlerini kontrol edin.',
    notesEn: 'Verify client-only vs server-side compatibility before joining multiplayer servers.',
  },
  'gta-v': {
    gameSlug: 'gta-v',
    gameName: 'Grand Theft Auto V',
    recommendedManager: 'OpenIV / Lenny\'s Mod Loader',
    targetFolder: '<GTA V>/mods/',
    stepsTr: [
      'Yalnızca hikâye modu (Single Player) için Script Hook V ve dinput8.dll kurun.',
      'OpenIV içinde Edit Mode açıp değişiklikleri doğrudan oyun yerine mods/ klasörüne uygulayın.',
      'Script (.asi/.dll) dosyalarını ana klasöre veya scripts/ dizinine kopyalayın.',
      'GTA Online girmeden önce tüm mod dosyalarını devre dışı bırakın.',
    ],
    stepsEn: [
      'Install Script Hook V and dinput8.dll for Single Player only.',
      'Enable Edit Mode in OpenIV and apply archive changes inside the mods/ folder.',
      'Copy script files (.asi/.dll) to the root or scripts/ folder as documented.',
      'Remove or disable all mods before entering GTA Online.',
    ],
    notesTr: 'GTA Online ile mod kullanımı kalıcı hesap yasağına neden olabilir.',
    notesEn: 'Using mods in GTA Online can result in a permanent account ban.',
  },
  'stardew-valley': {
    gameSlug: 'stardew-valley',
    gameName: 'Stardew Valley',
    recommendedManager: 'SMAPI / Stardrop',
    targetFolder: '<Stardew Valley>/Mods/',
    stepsTr: [
      'SMAPI (Stardew Modding API) kurulumunu tamamlayın ve Steam başlatma seçeneğini güncelleyin.',
      'İndirilen zip arşivini doğrudan Stardew Valley/Mods/ klasörüne çıkarın.',
      'Manifest.json dosyasının mod klasörünün birinci seviyesinde olduğundan emin olun.',
      'Oyunu SMAPI konsolu ile başlatıp güncelleme/uyarı mesajlarını inceleyin.',
    ],
    stepsEn: [
      'Install SMAPI and configure your launcher to start StardewModdingAPI.',
      'Extract the downloaded zip directly into <Stardew Valley>/Mods/.',
      'Ensure manifest.json resides inside the mod subfolder.',
      'Launch via SMAPI and check the console for compatibility notices.',
    ],
    notesTr: 'Content Patcher modlarını çalışması için Content Patcher kurulu olmalıdır.',
    notesEn: 'Content packs typically require Content Patcher to be installed first.',
  },
  bannerlord: {
    gameSlug: 'bannerlord',
    gameName: 'Mount & Blade II: Bannerlord',
    recommendedManager: 'Vortex / Novus Launcher',
    targetFolder: '<Mount & Blade II Bannerlord>/Modules/',
    stepsTr: [
      'Harmony, ButterLib, UIExtenderEx ve Mod Configuration Menu bağımlılıklarını en üste yerleştirin.',
      'Mod klasörünü oyun dizinindeki Modules/ içine çıkarın.',
      'Windows tarafından engellenen .dll dosyalarını Unblock-File veya launcher ile çözün.',
      'Bannerlord launcher içinde mod kutusunu işaretleyip başlatın.',
    ],
    stepsEn: [
      'Place Harmony, ButterLib, UIExtenderEx, and MCM at the top of the load order.',
      'Extract the mod folder into <Mount & Blade II Bannerlord>/Modules/.',
      'Unblock downloaded .dll files on Windows using PowerShell Unblock-File if needed.',
      'Enable the module in the Bannerlord launcher and start the game.',
    ],
    notesTr: 'Ana modüllerden sonra modları yükleme sırasına göre dizmek çökmeleri önler.',
    notesEn: 'Keep custom modules below Native/Sandbox/StoryMode base modules.',
  },
  rdr2: {
    gameSlug: 'rdr2',
    gameName: 'Red Dead Redemption 2',
    recommendedManager: 'Lenny\'s Mod Loader (LML)',
    targetFolder: '<Red Dead Redemption 2>/lml/',
    stepsTr: [
      'ScriptHookRDR2 ve Lenny\'s Mod Loader dosyalarını ana oyun dizinine kurun.',
      'Mod dosyalarını lml/ altındaki ilgili alt klasöre veya stream/ dizinine taşıyın.',
      'Mod Manager UI içinden modun aktif olduğunu kontrol edin.',
      'Yalnızca Hikâye Modu oturumunda oyuna giriş yapın.',
    ],
    stepsEn: [
      'Install ScriptHookRDR2 and Lenny\'s Mod Loader into the RDR2 root directory.',
      'Place mod packages under lml/ or stream/ according to the included structure.',
      'Verify the mod is enabled in the LML Mod Manager UI.',
      'Launch Red Dead Redemption 2 in Story Mode only.',
    ],
    notesTr: 'Red Dead Online öncesinde version.dll / dinput8.dll dosyalarını kaldırın.',
    notesEn: 'Remove loader DLLs before launching Red Dead Online.',
  },
  'fallout-4': {
    gameSlug: 'fallout-4',
    gameName: 'Fallout 4',
    recommendedManager: 'Mod Organizer 2 / Vortex',
    targetFolder: '<Fallout 4>/Data/',
    stepsTr: [
      'F4SE (Fallout 4 Script Extender) sürümünü oyun sürümünüzle (Next-Gen / 1.10.163) eşleştirin.',
      'Arşivi Mod Organizer 2 veya Vortex ile kurun ya da Data/ içine çıkarın.',
      'LOOT kullanarak .esp/.esm/.esl yükleme sırasını düzenleyin.',
      'Oyunu F4SE launcher üzerinden başlatın.',
    ],
    stepsEn: [
      'Match your F4SE build with your Fallout 4 version (Next-Gen or 1.10.163).',
      'Install the archive via Mod Organizer 2 or Vortex, or extract into Data/.',
      'Sort plugins (.esp/.esm/.esl) with LOOT.',
      'Launch via f4se_loader.exe.',
    ],
    notesTr: 'Fallout4Custom.ini içinde bInvalidateOlderFiles=1 ayarının aktif olduğundan emin olun.',
    notesEn: 'Ensure archive invalidation (bInvalidateOlderFiles=1) is enabled in Fallout4Custom.ini.',
  },
  terraria: {
    gameSlug: 'terraria',
    gameName: 'Terraria',
    recommendedManager: 'tModLoader (Steam)',
    targetFolder: '%USERPROFILE%/Documents/My Games/Terraria/tModLoader/Mods/',
    stepsTr: [
      'Steam üzerinden ücretsiz tModLoader istemcisini yükleyin.',
      '.tmod paketini Documents/My Games/Terraria/tModLoader/Mods/ klasörüne kopyalayın.',
      'tModLoader menüsünden Workshop -> Manage Mods ekranını açıp modu etkinleştirin.',
      'Reload Mods butonuna basarak değişiklikleri uygulayın.',
    ],
    stepsEn: [
      'Install the free tModLoader client via Steam.',
      'Copy the .tmod package into Documents/My Games/Terraria/tModLoader/Mods/.',
      'Open Workshop -> Manage Mods inside tModLoader and enable the mod.',
      'Select Reload Mods to apply the active mod list.',
    ],
    notesTr: 'Mod kaldırırken dünya/karakter yedeği almanız önerilir.',
    notesEn: 'Back up worlds and characters before disabling content mods.',
  },
};

const DEFAULT_FALLBACK_GUIDE: InstallGuide = {
  gameSlug: 'default',
  gameName: 'PC Game',
  recommendedManager: 'ModForge / Vortex / Manual',
  targetFolder: '<Game Directory>/Mods/',
  stepsTr: [
    'İndirdiğiniz arşivin SHA-256 özetini PowerShell komutuyla doğrulayın.',
    'Oyun sürümü ve zorunlu bağımlılık modlarını kontrol edin.',
    'Arşivi önerilen mod yöneticisine ekleyin veya oyunun Mods/ klasörüne çıkarın.',
    'Oyunu başlatmadan önce kayıt dosyalarınızın yedeğini alın.',
  ],
  stepsEn: [
    'Verify the downloaded archive SHA-256 checksum with the PowerShell command below.',
    'Check game version compatibility and required dependency mods.',
    'Import the archive into your mod manager or extract it into the game Mods/ directory.',
    'Back up your save files before launching.',
  ],
  notesTr: 'Kurulum sorunlarında mod sayfasındaki Bug Tracker ve Sürüm Geçmişi bölümünü inceleyin.',
  notesEn: 'Check the Bug Tracker and Version History tabs if you encounter issues.',
};

export function getInstallGuide(gameSlug: string): InstallGuide {
  const normalized = gameSlug.trim().toLowerCase();
  return INSTALL_GUIDES[normalized] ?? { ...DEFAULT_FALLBACK_GUIDE, gameSlug: normalized || 'default' };
}

export function buildSha256VerifyCommand(fileName: string): string {
  const safeName = (fileName || 'mod-archive.zip').replace(/"/g, '').trim() || 'mod-archive.zip';
  return `Get-FileHash "${safeName}" -Algorithm SHA256`;
}
