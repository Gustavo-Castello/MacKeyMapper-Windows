using System;
using System.Collections.Generic;
using System.Globalization;

namespace MacKeyMapper.Core;

/// <summary>
/// Textos do app em português, inglês e espanhol. Idioma automático pelo idioma do Windows;
/// qualquer outro idioma cai em inglês. Quem quiser outro idioma adiciona um dicionário
/// novo em <see cref="Packs"/>; a chave que falta cai no inglês.
/// </summary>
public static class Loc
{
    /// <summary>Idioma em uso ("pt", "en" ou "es"). Definido por <see cref="Apply"/>.</summary>
    public static string Current { get; private set; } = "en";

    /// <summary>Idiomas oferecidos no app: código e nome exibido.</summary>
    public static readonly (string Code, string Name)[] Choices =
    {
        ("auto", "Automático / Automatic / Automático"),
        ("pt", "Português"),
        ("en", "English"),
        ("es", "Español"),
    };

    /// <summary>
    /// Define o idioma: "auto" usa o idioma do Windows; "pt", "en" ou "es" força um deles.
    /// </summary>
    public static void Apply(string? preference)
    {
        string pref = (preference ?? "auto").Trim().ToLowerInvariant();
        if (pref is "pt" or "en" or "es") { Current = pref; return; }
        Current = FromCulture(CultureInfo.CurrentUICulture);
    }

    /// <summary>Converte uma cultura do Windows para um dos idiomas suportados.</summary>
    public static string FromCulture(CultureInfo culture)
    {
        return culture.TwoLetterISOLanguageName.ToLowerInvariant() switch
        {
            "pt" => "pt",
            "es" => "es",
            _ => "en",
        };
    }

    /// <summary>Texto traduzido para a chave; se faltar no idioma atual, usa inglês; se faltar, a própria chave.</summary>
    public static string T(string key)
    {
        if (Packs.TryGetValue(Current, out var pack) && pack.TryGetValue(key, out var s)) return s;
        if (Packs["en"].TryGetValue(key, out var en)) return en;
        return key;
    }

    /// <summary>Texto com argumentos no formato de string.Format (ex.: "{0}").</summary>
    public static string T(string key, params object[] args) => string.Format(CultureInfo.InvariantCulture, T(key), args);

    private static readonly Dictionary<string, Dictionary<string, string>> Packs = new()
    {
        ["en"] = new Dictionary<string, string>
        {
            // Janela principal
            ["win.title"] = "MacKeyMapper",
            ["win.subtitle"] = "Your Apple Magic Keyboard working like on a Mac.",
            ["win.hook.active"] = "Remapping active",
            ["win.hook.paused"] = "Remapping paused",
            ["win.driverOk"] = "Keyboard ready (no driver)",
            ["win.battery.none"] = "Keyboard not found",
            ["win.battery.unavailable"] = "Battery unavailable",
            ["win.battery.cable"] = "On cable",
            ["win.battery.charging"] = "Keyboard: charging",
            ["win.battery.charging.pct"] = "Keyboard: {0}% (charging)",
            ["win.battery.full"] = "Keyboard: {0}% (on cable, fully charged)",
            ["win.battery.pct"] = "Keyboard: {0}%",
            ["win.maps.title"] = "Key mappings",
            ["win.maps.hint"] = "What each key does. Double-click a row to edit.",
            ["win.btn.add"] = "+ Add",
            ["win.btn.detect"] = "Detect key...",
            ["win.btn.topRow"] = "Mac top row",
            ["win.btn.edit"] = "Edit",
            ["win.btn.remove"] = "Remove",
            ["win.btn.openConfig"] = "Open settings folder",
            ["win.btn.close"] = "Close to tray",
            ["win.col.enabled"] = "Enabled",
            ["win.col.name"] = "Name",
            ["win.col.key"] = "Key",
            ["win.col.fn"] = "fn",
            ["win.col.action"] = "Action",
            ["win.col.argument"] = "Argument",
            ["win.col.suppress"] = "Suppress",
            ["win.quick.title"] = "QUICK SETTINGS",
            ["win.quick.macShortcuts"] = "Mac-style shortcuts",
            ["win.quick.macShortcuts.sub"] = "⌘C/⌘V, save, zoom, screenshots ⌘⇧3/⌘⇧4…",
            ["win.quick.macFull"] = "Full Mac mode",
            ["win.quick.macFull.sub"] = "⌘L, ⌘D, ⌘R, ⌘Tab, ⌘Space",
            ["win.quick.battery"] = "Battery in tray",
            ["win.quick.battery.sub"] = "Icon with the keyboard's charge",
            ["win.quick.cable"] = "Charge-only cable",
            ["win.quick.cable.sub"] = "fn works with the cable plugged in",
            ["win.quick.startup"] = "Start with Windows",
            ["win.quick.startup.sub"] = "Open together with the system",
            ["win.quick.language"] = "Language",
            ["win.quick.language.sub"] = "Restart the app to apply",
            ["win.saved.auto"] = "Changes are saved automatically.",
            ["win.powered"] = "Powered by",
            ["win.cable.waitingAdmin"] = "Waiting for administrator permission…",
            ["win.cable.noChange"] = "Nothing changed (permission denied?).",
            ["win.cable.on"] = "Charge-only cable is on. If the cable is plugged in, reconnect it.",
            ["win.cable.off"] = "Charge-only cable is off. Reconnect the cable to use the keyboard over USB.",

            // Menu da bandeja
            ["tray.open"] = "Open settings…",
            ["tray.pause"] = "Pause remapping",
            ["tray.resume"] = "Resume remapping",
            ["tray.startup"] = "Start with Windows",
            ["tray.macShortcuts"] = "Mac-style shortcuts (⌘C/⌘V/⌘S/print…)",
            ["tray.macFull"] = "Full Mac mode (⌘L/⌘D/⌘R/⌘Tab)",
            ["tray.battery"] = "Show battery in tray",
            ["tray.patch"] = "Fix fn on Apple keyboard",
            ["tray.patch.tip"] = "Applies the fn fix (fn→F24) again if a new or re-paired Apple keyboard lost it.",
            ["tray.cable"] = "Charge-only cable (fn works with the cable)",
            ["tray.cable.tip"] = "With the cable plugged in, the keyboard stays on Bluetooth (fn keeps working) and the cable only charges. Asks for administrator rights.",
            ["tray.checkUpdates"] = "Check for updates",
            ["tray.updateNotices"] = "Notify about new versions",
            ["tray.updateTo"] = "Update to version {0}…",
            ["tray.openFolder"] = "Open settings folder",
            ["tray.exit"] = "Exit",
            ["tray.status.app"] = "MacKeyMapper",
            ["tray.status.active"] = "active",
            ["tray.status.paused"] = "paused",
            ["tray.status.fnOn"] = "fn on (F24)",
            ["tray.status.fnOff"] = "fn not set up",
            ["tray.status.stopped"] = "stopped",

            // Avisos e diálogos
            ["msg.hookFailed.title"] = "MacKeyMapper",
            ["msg.hookFailed"] = "Could not install the keyboard hook.\n\n{0}\n\nThe app stays open, but remapping stays off until this is fixed (try restarting the app; some antivirus programs block keyboard hooks).",
            ["msg.autopatch.detected"] = "Apple keyboard detected, adjusting fn…",
            ["msg.autopatch.manual"] = "Apple keyboard detected. Open the tray menu and click \"Fix fn on Apple keyboard\".",
            ["msg.autopatch.ok"] = "Apple keyboard adjusted ✓ (fn ready)",
            ["msg.autopatch.fail"] = "Could not adjust it automatically. Use \"Fix fn on Apple keyboard\" in the tray menu.",
            ["msg.patch.notFound"] = "Could not find the keyboard fix to apply.",
            ["msg.patch.running"] = "Adjusting the keyboard…",
            ["msg.patch.ok"] = "Keyboard adjusted ✓ (fn ready)",
            ["msg.cable.noScript"] = "Could not find the charge-only cable script. Reinstall MacKeyMapper.",
            ["msg.cable.setupMissing"] = "Could not find the installer files.\n\nExtract MacKeyMapper-Setup.zip completely into a folder (right-click > Extract All) and open Setup.exe from inside that folder.",
            ["msg.update.uptodate"] = "You already have the latest version ({0}).",
            ["msg.update.available"] = "Version {0} is available. Click here to update.",
            ["msg.update.ask"] = "Install MacKeyMapper {0} now?\n\nThe app downloads the new version from GitHub, asks for administrator permission once and restarts by itself. Your settings are kept.\n\nCurrent version: {1}",
            ["msg.update.title"] = "Update MacKeyMapper",
            ["msg.update.downloading"] = "Downloading version {0}…",
            ["msg.update.cancelled"] = "Update cancelled.",
            ["msg.update.failed"] = "Could not update: {0}",
            ["msg.uninstall.done"] = "MacKeyMapper was removed. Restart the PC to restore the default fn key behaviour. If the keyboard cable is plugged in, unplug it and plug it back in.",
            ["msg.uninstall.ask"] = "Remove MacKeyMapper from this computer?",
        },

        ["pt"] = new Dictionary<string, string>
        {
            ["win.title"] = "MacKeyMapper",
            ["win.subtitle"] = "Seu Apple Magic Keyboard funcionando como no Mac.",
            ["win.hook.active"] = "Remapeamento ativo",
            ["win.hook.paused"] = "Remapeamento pausado",
            ["win.driverOk"] = "Teclado pronto (sem driver)",
            ["win.battery.none"] = "Teclado não encontrado",
            ["win.battery.unavailable"] = "Bateria indisponível",
            ["win.battery.cable"] = "No cabo",
            ["win.battery.charging"] = "Teclado: carregando",
            ["win.battery.charging.pct"] = "Teclado: {0}% (carregando)",
            ["win.battery.full"] = "Teclado: {0}% (no cabo, carga completa)",
            ["win.battery.pct"] = "Teclado: {0}%",
            ["win.maps.title"] = "Mapeamentos",
            ["win.maps.hint"] = "O que cada tecla faz. Duplo-clique numa linha para editar.",
            ["win.btn.add"] = "+ Adicionar",
            ["win.btn.detect"] = "Detectar tecla...",
            ["win.btn.topRow"] = "Fileira superior do Mac",
            ["win.btn.edit"] = "Editar",
            ["win.btn.remove"] = "Remover",
            ["win.btn.openConfig"] = "Abrir pasta de configuração",
            ["win.btn.close"] = "Fechar para a bandeja",
            ["win.col.enabled"] = "Ativo",
            ["win.col.name"] = "Nome",
            ["win.col.key"] = "Tecla",
            ["win.col.fn"] = "fn",
            ["win.col.action"] = "Ação",
            ["win.col.argument"] = "Argumento",
            ["win.col.suppress"] = "Suprimir",
            ["win.quick.title"] = "AJUSTES RÁPIDOS",
            ["win.quick.macShortcuts"] = "Atalhos estilo Mac",
            ["win.quick.macShortcuts.sub"] = "⌘C/⌘V, salvar, zoom, prints ⌘⇧3/⌘⇧4…",
            ["win.quick.macFull"] = "Modo Mac completo",
            ["win.quick.macFull.sub"] = "⌘L, ⌘D, ⌘R, ⌘Tab, ⌘Espaço",
            ["win.quick.battery"] = "Bateria na bandeja",
            ["win.quick.battery.sub"] = "Ícone com a carga do teclado",
            ["win.quick.cable"] = "Cabo só carrega",
            ["win.quick.cable.sub"] = "fn funciona com o cabo ligado",
            ["win.quick.startup"] = "Iniciar com o Windows",
            ["win.quick.startup.sub"] = "Abrir junto com o sistema",
            ["win.quick.language"] = "Idioma",
            ["win.quick.language.sub"] = "Reinicie o app para aplicar",
            ["win.saved.auto"] = "As alterações são salvas automaticamente.",
            ["win.powered"] = "Powered by",
            ["win.cable.waitingAdmin"] = "Aguardando a permissão de administrador…",
            ["win.cable.noChange"] = "Nada mudou (permissão negada?).",
            ["win.cable.on"] = "Cabo só carrega ligado. Se o cabo estiver conectado, reconecte-o.",
            ["win.cable.off"] = "Cabo só carrega desligado. Reconecte o cabo para usar o teclado pela USB.",

            ["tray.open"] = "Abrir configuração…",
            ["tray.pause"] = "Pausar remapeamento",
            ["tray.resume"] = "Retomar remapeamento",
            ["tray.startup"] = "Iniciar com o Windows",
            ["tray.macShortcuts"] = "Atalhos estilo Mac (⌘C/⌘V/⌘S/print…)",
            ["tray.macFull"] = "Modo Mac completo (⌘L/⌘D/⌘R/⌘Tab)",
            ["tray.battery"] = "Mostrar bateria na bandeja",
            ["tray.patch"] = "Ajustar fn do teclado Apple",
            ["tray.patch.tip"] = "Reaplica o ajuste (fn→F24) caso um teclado Apple novo ou re-pareado tenha perdido o patch.",
            ["tray.cable"] = "Cabo só carrega (fn também no cabo)",
            ["tray.cable.tip"] = "Com o cabo ligado, o teclado continua no Bluetooth (o fn segue funcionando) e o cabo só carrega. Pede administrador.",
            ["tray.checkUpdates"] = "Procurar atualizações",
            ["tray.updateNotices"] = "Avisar sobre novas versões",
            ["tray.updateTo"] = "Atualizar para a versão {0}…",
            ["tray.openFolder"] = "Abrir pasta de configuração",
            ["tray.exit"] = "Sair",
            ["tray.status.app"] = "MacKeyMapper",
            ["tray.status.active"] = "ativo",
            ["tray.status.paused"] = "pausado",
            ["tray.status.fnOn"] = "fn ativo (F24)",
            ["tray.status.fnOff"] = "fn não ativado",
            ["tray.status.stopped"] = "parado",

            ["msg.hookFailed.title"] = "MacKeyMapper",
            ["msg.hookFailed"] = "Não foi possível instalar o hook de teclado.\n\n{0}\n\nO app continuará aberto, mas o remapeamento ficará inativo até que o problema seja resolvido (tente reiniciar o app; alguns antivírus bloqueiam hooks de teclado).",
            ["msg.autopatch.detected"] = "Teclado Apple detectado — ajustando o fn…",
            ["msg.autopatch.manual"] = "Teclado Apple detectado. Abra o menu da bandeja e clique em \"Ajustar fn do teclado Apple\".",
            ["msg.autopatch.ok"] = "Teclado Apple ajustado ✓ (fn pronto)",
            ["msg.autopatch.fail"] = "Não consegui ajustar automaticamente. Use \"Ajustar fn do teclado Apple\" no menu da bandeja.",
            ["msg.patch.notFound"] = "Não encontrei o ajuste do teclado para aplicar.",
            ["msg.patch.running"] = "Ajustando o teclado…",
            ["msg.patch.ok"] = "Teclado ajustado ✓ (fn pronto)",
            ["msg.cable.noScript"] = "Não encontrei o script do modo cabo. Reinstale o MacKeyMapper.",
            ["msg.cable.setupMissing"] = "Não encontrei os arquivos do instalador.\n\nExtraia o arquivo MacKeyMapper-Setup.zip inteiro para uma pasta (botão direito > Extrair tudo) e abra o Setup.exe de dentro dessa pasta.",
            ["msg.update.uptodate"] = "Você já está na versão mais recente ({0}).",
            ["msg.update.available"] = "Versão {0} disponível. Clique aqui para atualizar.",
            ["msg.update.ask"] = "Instalar o MacKeyMapper {0} agora?\n\nO app baixa a versão nova do GitHub, pede permissão de administrador uma vez e reinicia sozinho. Suas configurações são mantidas.\n\nVersão atual: {1}",
            ["msg.update.title"] = "Atualizar MacKeyMapper",
            ["msg.update.downloading"] = "Baixando a versão {0}…",
            ["msg.update.cancelled"] = "Atualização cancelada.",
            ["msg.update.failed"] = "Não consegui atualizar: {0}",
            ["msg.uninstall.done"] = "MacKeyMapper foi removido. Reinicie o PC para a tecla fn voltar ao comportamento padrão. Se o cabo do teclado estiver conectado, desconecte e conecte de novo.",
            ["msg.uninstall.ask"] = "Remover o MacKeyMapper deste computador?",
        },

        ["es"] = new Dictionary<string, string>
        {
            ["win.title"] = "MacKeyMapper",
            ["win.subtitle"] = "Tu Apple Magic Keyboard funcionando como en Mac.",
            ["win.hook.active"] = "Remapeo activo",
            ["win.hook.paused"] = "Remapeo en pausa",
            ["win.driverOk"] = "Teclado listo (sin controlador)",
            ["win.battery.none"] = "Teclado no encontrado",
            ["win.battery.unavailable"] = "Batería no disponible",
            ["win.battery.cable"] = "Con cable",
            ["win.battery.charging"] = "Teclado: cargando",
            ["win.battery.charging.pct"] = "Teclado: {0}% (cargando)",
            ["win.battery.full"] = "Teclado: {0}% (con cable, carga completa)",
            ["win.battery.pct"] = "Teclado: {0}%",
            ["win.maps.title"] = "Asignaciones",
            ["win.maps.hint"] = "Qué hace cada tecla. Doble clic en una fila para editar.",
            ["win.btn.add"] = "+ Agregar",
            ["win.btn.detect"] = "Detectar tecla...",
            ["win.btn.topRow"] = "Fila superior de Mac",
            ["win.btn.edit"] = "Editar",
            ["win.btn.remove"] = "Quitar",
            ["win.btn.openConfig"] = "Abrir carpeta de configuración",
            ["win.btn.close"] = "Cerrar a la bandeja",
            ["win.col.enabled"] = "Activo",
            ["win.col.name"] = "Nombre",
            ["win.col.key"] = "Tecla",
            ["win.col.fn"] = "fn",
            ["win.col.action"] = "Acción",
            ["win.col.argument"] = "Argumento",
            ["win.col.suppress"] = "Suprimir",
            ["win.quick.title"] = "AJUSTES RÁPIDOS",
            ["win.quick.macShortcuts"] = "Atajos estilo Mac",
            ["win.quick.macShortcuts.sub"] = "⌘C/⌘V, guardar, zoom, capturas ⌘⇧3/⌘⇧4…",
            ["win.quick.macFull"] = "Modo Mac completo",
            ["win.quick.macFull.sub"] = "⌘L, ⌘D, ⌘R, ⌘Tab, ⌘Espacio",
            ["win.quick.battery"] = "Batería en la bandeja",
            ["win.quick.battery.sub"] = "Icono con la carga del teclado",
            ["win.quick.cable"] = "Cable solo carga",
            ["win.quick.cable.sub"] = "fn funciona con el cable conectado",
            ["win.quick.startup"] = "Iniciar con Windows",
            ["win.quick.startup.sub"] = "Abrir junto con el sistema",
            ["win.quick.language"] = "Idioma",
            ["win.quick.language.sub"] = "Reinicia la app para aplicar",
            ["win.saved.auto"] = "Los cambios se guardan automáticamente.",
            ["win.powered"] = "Powered by",
            ["win.cable.waitingAdmin"] = "Esperando el permiso de administrador…",
            ["win.cable.noChange"] = "No cambió nada (¿permiso denegado?).",
            ["win.cable.on"] = "Cable solo carga activado. Si el cable está conectado, vuelve a conectarlo.",
            ["win.cable.off"] = "Cable solo carga desactivado. Vuelve a conectar el cable para usar el teclado por USB.",

            ["tray.open"] = "Abrir configuración…",
            ["tray.pause"] = "Pausar remapeo",
            ["tray.resume"] = "Reanudar remapeo",
            ["tray.startup"] = "Iniciar con Windows",
            ["tray.macShortcuts"] = "Atajos estilo Mac (⌘C/⌘V/⌘S/impr…)",
            ["tray.macFull"] = "Modo Mac completo (⌘L/⌘D/⌘R/⌘Tab)",
            ["tray.battery"] = "Mostrar batería en la bandeja",
            ["tray.patch"] = "Ajustar fn del teclado Apple",
            ["tray.patch.tip"] = "Vuelve a aplicar el ajuste (fn→F24) si un teclado Apple nuevo o re-emparejado lo perdió.",
            ["tray.cable"] = "Cable solo carga (fn también con el cable)",
            ["tray.cable.tip"] = "Con el cable conectado, el teclado sigue en Bluetooth (fn sigue funcionando) y el cable solo carga. Pide permisos de administrador.",
            ["tray.checkUpdates"] = "Buscar actualizaciones",
            ["tray.updateNotices"] = "Avisar sobre nuevas versiones",
            ["tray.updateTo"] = "Actualizar a la versión {0}…",
            ["tray.openFolder"] = "Abrir carpeta de configuración",
            ["tray.exit"] = "Salir",
            ["tray.status.app"] = "MacKeyMapper",
            ["tray.status.active"] = "activo",
            ["tray.status.paused"] = "en pausa",
            ["tray.status.fnOn"] = "fn activo (F24)",
            ["tray.status.fnOff"] = "fn sin ajustar",
            ["tray.status.stopped"] = "detenido",

            ["msg.hookFailed.title"] = "MacKeyMapper",
            ["msg.hookFailed"] = "No se pudo instalar el hook del teclado.\n\n{0}\n\nLa app sigue abierta, pero el remapeo queda inactivo hasta resolver el problema (prueba reiniciar la app; algunos antivirus bloquean los hooks de teclado).",
            ["msg.autopatch.detected"] = "Teclado Apple detectado, ajustando fn…",
            ["msg.autopatch.manual"] = "Teclado Apple detectado. Abre el menú de la bandeja y haz clic en \"Ajustar fn del teclado Apple\".",
            ["msg.autopatch.ok"] = "Teclado Apple ajustado ✓ (fn listo)",
            ["msg.autopatch.fail"] = "No pude ajustarlo automáticamente. Usa \"Ajustar fn del teclado Apple\" en el menú de la bandeja.",
            ["msg.patch.notFound"] = "No encontré el ajuste del teclado para aplicar.",
            ["msg.patch.running"] = "Ajustando el teclado…",
            ["msg.patch.ok"] = "Teclado ajustado ✓ (fn listo)",
            ["msg.cable.noScript"] = "No encontré el script del modo cable. Vuelve a instalar MacKeyMapper.",
            ["msg.cable.setupMissing"] = "No encontré los archivos del instalador.\n\nExtrae MacKeyMapper-Setup.zip completo en una carpeta (clic derecho > Extraer todo) y abre Setup.exe desde dentro de esa carpeta.",
            ["msg.update.uptodate"] = "Ya tienes la versión más reciente ({0}).",
            ["msg.update.available"] = "Versión {0} disponible. Haz clic aquí para actualizar.",
            ["msg.update.ask"] = "¿Instalar MacKeyMapper {0} ahora?\n\nLa app descarga la versión nueva de GitHub, pide permiso de administrador una vez y se reinicia sola. Tus configuraciones se mantienen.\n\nVersión actual: {1}",
            ["msg.update.title"] = "Actualizar MacKeyMapper",
            ["msg.update.downloading"] = "Descargando la versión {0}…",
            ["msg.update.cancelled"] = "Actualización cancelada.",
            ["msg.update.failed"] = "No pude actualizar: {0}",
            ["msg.uninstall.done"] = "MacKeyMapper se eliminó. Reinicia el PC para que la tecla fn vuelva al comportamiento normal. Si el cable del teclado está conectado, desconéctalo y vuelve a conectarlo.",
            ["msg.uninstall.ask"] = "¿Quitar MacKeyMapper de este equipo?",
        },
    };
}
