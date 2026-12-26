namespace LuxoraView.Services;

/// <summary>Ergänzende Linux-spezifische Übersetzungen (Deutsch → en, fr, es, it) für Dialoge, Plattform-Services und Drucken.</summary>
public static class LocTableLinux
{
    public static readonly Dictionary<string, string[]> Map = new()
    {
        // AboutWindow
        ["Schneller, moderner Fotoviewer für Linux"] = new[]
        {
            "Fast, modern photo viewer for Linux",
            "Visionneuse de photos rapide et moderne pour Linux",
            "Visor de fotos rápido y moderno para Linux",
            "Visualizzatore di foto veloce e moderno per Linux"
        },
        ["Nur Viewer – keine Bibliothek, keine Bildbearbeitung. Zum Bearbeiten übergibt LuxoraView die Datei an ein externes Bildbearbeitungsprogramm."] = new[]
        {
            "Viewer only – no library, no image editing. For editing, LuxoraView hands the file over to an external image editor.",
            "Visionneuse uniquement – pas de bibliothèque, pas de retouche. Pour éditer, LuxoraView transmet le fichier à un éditeur d'images externe.",
            "Solo visor: sin biblioteca ni edición de imágenes. Para editar, LuxoraView envía el archivo a un editor de imágenes externo.",
            "Solo visualizzatore – nessuna libreria, nessun fotoritocco. Per modificare, LuxoraView passa il file a un editor di immagini esterno."
        },
        ["Alle Marken gehören ihren jeweiligen Inhabern. LuxoraView ist ein unabhängiges Projekt."] = new[]
        {
            "All trademarks belong to their respective owners. LuxoraView is an independent project.",
            "Toutes les marques appartiennent à leurs propriétaires respectifs. LuxoraView est un projet indépendant.",
            "Todas las marcas pertenecen a sus respectivos propietarios. LuxoraView es un proyecto independiente.",
            "Tutti i marchi appartengono ai rispettivi proprietari. LuxoraView è un progetto indipendente."
        },
        ["Oberflächen-Framework (Plattformübergreifend) – MIT"] = new[]
        {
            "Cross-platform UI framework – MIT",
            "Framework d'interface multiplateforme – MIT",
            "Framework de interfaz multiplataforma – MIT",
            "Framework UI multipiattaforma – MIT"
        },
        ["2D-Grafik- und Bild-Rendering – MIT"] = new[]
        {
            "2D graphics and image rendering – MIT",
            "Rendu graphique 2D et d'images – MIT",
            "Renderizado de gráficos 2D e imágenes – MIT",
            "Rendering grafico 2D e di immagini – MIT"
        },
        ["SVG-Darstellung über Skia – MIT"] = new[]
        {
            "SVG rendering via Skia – MIT",
            "Rendu SVG via Skia – MIT",
            "Renderizado SVG mediante Skia – MIT",
            "Rendering SVG tramite Skia – MIT"
        },
        ["RAW-Entwicklung – LGPL 2.1 / CDDL (Systembibliothek)"] = new[]
        {
            "RAW development – LGPL 2.1 / CDDL (system library)",
            "Développement RAW – LGPL 2.1 / CDDL (bibliothèque système)",
            "Revelado RAW – LGPL 2.1 / CDDL (biblioteca del sistema)",
            "Sviluppo RAW – LGPL 2.1 / CDDL (libreria di sistema)"
        },
        ["Symbole für die Oberfläche – MIT"] = new[]
        {
            "User interface icons – MIT",
            "Icônes de l'interface – MIT",
            "Iconos de la interfaz – MIT",
            "Icone dell'interfaccia – MIT"
        },
        ["Texterkennung (OCR) – Apache-2.0, separat installiert"] = new[]
        {
            "Optical character recognition (OCR) – Apache-2.0, installed separately",
            "Reconnaissance de texte (OCR) – Apache-2.0, installé séparément",
            "Reconocimiento de texto (OCR) – Apache-2.0, instalado por separado",
            "Riconoscimento testo (OCR) – Apache-2.0, installato separatamente"
        },
        ["Upload (Ordner, WebDAV, FTPS, SFTP)"] = new[]
        {
            "Upload (Folder, WebDAV, FTPS, SFTP)",
            "Téléverser (Dossier, WebDAV, FTPS, SFTP)",
            "Subir (Carpeta, WebDAV, FTPS, SFTP)",
            "Carica (Cartella, WebDAV, FTPS, SFTP)"
        },

        // AssociationsWindow
        ["Wähle die Bildformate aus und klicke „Als Standard für ausgewählte Typen festlegen (xdg-mime)“. LuxoraView trägt sich dann für den aktuellen Benutzer (ohne Root-Rechte) als Standardprogramm für die gewählten MIME-Typen ein."] = new[]
        {
            "Select the image formats and click \"Set as default for selected types (xdg-mime)\". LuxoraView will register itself for the current user (without root privileges) as the default application for the selected MIME types.",
            "Sélectionnez les formats d'image et cliquez sur « Définir par défaut pour les types sélectionnés (xdg-mime) ». LuxoraView s'enregistrera pour l'utilisateur actuel (sans droits root) comme application par défaut.",
            "Seleccione los formatos de imagen y haga clic en «Establecer como predeterminado para los tipos seleccionados (xdg-mime)». LuxoraView se registrará para el usuario actual (sin permisos root) como aplicación predeterminada.",
            "Seleziona i formati immagine e fai clic su «Imposta come predefinito per i tipi selezionati (xdg-mime)». LuxoraView si registrerà per l'utente corrente (senza privilegi di root) come app predefinita."
        },
        ["Als Standard für ausgewählte Typen festlegen (xdg-mime)"] = new[]
        {
            "Set as default for selected types (xdg-mime)",
            "Définir par défaut pour les types sélectionnés (xdg-mime)",
            "Establecer como predeterminado para los tipos seleccionados (xdg-mime)",
            "Imposta come predefinito per i tipi selezionati (xdg-mime)"
        },
        ["Standard-Apps öffnen"] = new[]
        {
            "Open Default Apps",
            "Ouvrir les applications par défaut",
            "Abrir aplicaciones predeterminadas",
            "Apri app predefinite"
        },
        ["Miniaturen im Dateimanager: Der Thumbnailer für PSD, RAW, Affinity, EPS usw. wird automatisch mit dem LuxoraView-Paket installiert."] = new[]
        {
            "File manager thumbnails: The thumbnailer for PSD, RAW, Affinity, EPS, etc. is installed automatically with the LuxoraView package.",
            "Miniatures du gestionnaire de fichiers : le générateur de miniatures pour PSD, RAW, Affinity, EPS, etc. est installé automatiquement avec le paquet LuxoraView.",
            "Miniaturas del gestor de archivos: el generador de miniaturas para PSD, RAW, Affinity, EPS, etc. se instala automáticamente con el paquete LuxoraView.",
            "Miniature nel gestore file: il generatore di miniature per PSD, RAW, Affinity, EPS, ecc. viene installato automaticamente con il pacchetto LuxoraView."
        },
        ["{0} Format(e) als Standard für LuxoraView festgelegt (xdg-mime)."] = new[]
        {
            "{0} format(s) set as default for LuxoraView (xdg-mime).",
            "{0} format(s) défini(s) par défaut pour LuxoraView (xdg-mime).",
            "{0} formato(s) establecido(s) como predeterminado(s) para LuxoraView (xdg-mime).",
            "{0} formato/i impostato/i come predefinito/i per LuxoraView (xdg-mime)."
        },
        [".{0} als Standard für LuxoraView festgelegt."] = new[]
        {
            ".{0} set as default for LuxoraView.",
            ".{0} défini par défaut pour LuxoraView.",
            ".{0} establecido como predeterminado para LuxoraView.",
            ".{0} impostato come predefinito per LuxoraView."
        },
        ["Registrierung für die ausgewählten Formate entfernt."] = new[]
        {
            "Registration removed for the selected formats.",
            "Enregistrement supprimé pour les formats sélectionnés.",
            "Registro eliminado para los formatos seleccionados.",
            "Registrazione rimossa per i formati selezionati."
        },

        // SettingsWindow
        ["Fenstermodus halbtransparent (nur mit Compositor, nach Neustart)"] = new[]
        {
            "Semi-transparent window mode (requires compositor, after restart)",
            "Mode fenêtre semi-transparent (nécessite un compositeur, après redémarrage)",
            "Modo ventana semitransparente (requiere compositor, tras reiniciar)",
            "Modalità finestra semitrasparente (richiede compositor, dopo il riavvio)"
        },
        ["Hardwarebeschleunigung (GPU) für die Darstellung"] = new[]
        {
            "Hardware acceleration (GPU) for rendering",
            "Accélération matérielle (GPU) pour le rendu",
            "Aceleración por hardware (GPU) para el renderizado",
            "Accelerazione hardware (GPU) per il rendering"
        },
        ["Bildbearbeitungsprogramm suchen"] = new[]
        {
            "Find image editor automatically",
            "Rechercher un éditeur d'images",
            "Buscar editor de imágenes automáticamente",
            "Cerca editor di immagini automaticamente"
        },
        ["Kein Bildbearbeitungsprogramm gefunden."] = new[]
        {
            "No image editor found.",
            "Aucun éditeur d'images trouvé.",
            "No se encontró ningún editor de imágenes.",
            "Nessun editor di immagini trovato."
        },
        ["Gefunden: {0}"] = new[]
        {
            "Found: {0}",
            "Trouvé : {0}",
            "Encontrado: {0}",
            "Trovato: {0}"
        },
        ["Für die Texterkennung unter Linux wird Tesseract verwendet. Fehlende Sprachpakete lassen sich über den Paketmanager installieren (z. B. tesseract-ocr-deu, tesseract-ocr-eng, tesseract-ocr-fra, tesseract-ocr-spa, tesseract-ocr-ita)."] = new[]
        {
            "Tesseract is used for text recognition on Linux. Missing language packs can be installed via your package manager (e.g. tesseract-ocr-deu, tesseract-ocr-eng, tesseract-ocr-fra, tesseract-ocr-spa, tesseract-ocr-ita).",
            "Tesseract est utilisé pour la reconnaissance de texte sous Linux. Les paquets de langue manquants peuvent être installés via le gestionnaire de paquets (ex. tesseract-ocr-deu, tesseract-ocr-eng, tesseract-ocr-fra, tesseract-ocr-spa, tesseract-ocr-ita).",
            "Se utiliza Tesseract para el reconocimiento de texto en Linux. Los paquetes de idioma faltantes pueden instalarse con el gestor de paquetes (p. ej. tesseract-ocr-deu, tesseract-ocr-eng, tesseract-ocr-fra, tesseract-ocr-spa, tesseract-ocr-ita).",
            "Su Linux viene utilizzato Tesseract per il riconoscimento del testo. I pacchetti lingua mancanti possono essere installati tramite il gestore pacchetti (es. tesseract-ocr-deu, tesseract-ocr-eng, tesseract-ocr-fra, tesseract-ocr-spa, tesseract-ocr-ita)."
        },
        ["Ghostscript (PDF, PS, EPS)"] = new[]
        {
            "Ghostscript (PDF, PS, EPS)",
            "Ghostscript (PDF, PS, EPS)",
            "Ghostscript (PDF, PS, EPS)",
            "Ghostscript (PDF, PS, EPS)"
        },
        ["Ghostscript ist installiert (PDF, AI, PS und EPS in voller Auflösung)."] = new[]
        {
            "Ghostscript is installed (PDF, AI, PS and EPS at full resolution).",
            "Ghostscript est installé (PDF, AI, PS et EPS en pleine résolution).",
            "Ghostscript está instalado (PDF, AI, PS y EPS a máxima resolución).",
            "Ghostscript è installato (PDF, AI, PS ed EPS alla massima risoluzione)."
        },
        ["Ghostscript ist nicht installiert. Für PDF, AI, PS und EPS in voller Auflösung bitte das Paket „ghostscript“ über den Paketmanager installieren."] = new[]
        {
            "Ghostscript is not installed. For full-resolution PDF, AI, PS and EPS, please install the \"ghostscript\" package via your package manager.",
            "Ghostscript n'est pas installé. Pour les fichiers PDF, AI, PS et EPS en pleine résolution, installez le paquet « ghostscript » via votre gestionnaire de paquets.",
            "Ghostscript no está instalado. Para PDF, AI, PS y EPS a máxima resolución, instale el paquete «ghostscript» con su gestor de paquetes.",
            "Ghostscript non è installato. Per PDF, AI, PS ed EPS alla massima risoluzione, installa il pacchetto «ghostscript» tramite il gestore pacchetti."
        },
        ["Ghostscript installieren …"] = new[]
        {
            "Install Ghostscript …",
            "Installer Ghostscript …",
            "Instalar Ghostscript …",
            "Installa Ghostscript …"
        },
        ["Ghostscript installiert."] = new[]
        {
            "Ghostscript installed.",
            "Ghostscript installé.",
            "Ghostscript instalado.",
            "Ghostscript installato."
        },
        ["Ghostscript bitte über den Paketmanager der Distribution installieren (Paket „ghostscript“)."] = new[]
        {
            "Please install Ghostscript via your distribution's package manager (package \"ghostscript\").",
            "Veuillez installer Ghostscript via le gestionnaire de paquets de votre distribution (paquet « ghostscript »).",
            "Instale Ghostscript a través del gestor de paquetes de su distribución (paquete «ghostscript»).",
            "Installa Ghostscript tramite il gestore pacchetti della tua distribuzione (pacchetto «ghostscript»)."
        },
        ["Programme"] = new[] { "Programs", "Programmes", "Programas", "Programmi" },
        ["Alle Dateien"] = new[] { "All files", "Tous les fichiers", "Todos los archivos", "Tutti i file" },

        // TargetEditWindow & UploadWindow
        ["Ordner / Netzlaufwerk (z. B. Sync-Ordner von Resilio, pCloud, Nextcloud)"] = new[]
        {
            "Folder / network mount (e.g. sync folder from Resilio, pCloud, Nextcloud)",
            "Dossier / partage réseau (ex. dossier synchronisé Resilio, pCloud, Nextcloud)",
            "Carpeta / recurso de red (p. ej. carpeta sincronizada de Resilio, pCloud, Nextcloud)",
            "Cartella / unità di rete (es. cartella sincronizzata di Resilio, pCloud, Nextcloud)"
        },
        ["Ordner (z. B. /home/benutzer/Sync/Fotos oder gemountete Freigabe)"] = new[]
        {
            "Folder (e.g. /home/user/Sync/Photos or mounted share)",
            "Dossier (ex. /home/utilisateur/Sync/Photos ou partage monté)",
            "Carpeta (p. ej. /home/usuario/Sync/Fotos o recurso montado)",
            "Cartella (es. /home/utente/Sync/Foto o condivisione montata)"
        },
        ["Zielort wählen. Sync-Ordner (Resilio, pCloud, Nextcloud) lassen sich als lokaler Ordner oder gemountete Freigabe anlegen, außerdem WebDAV, FTPS und SFTP."] = new[]
        {
            "Choose a destination. Sync folders (Resilio, pCloud, Nextcloud) can be added as a local folder or mounted share, as well as WebDAV, FTPS and SFTP.",
            "Choisissez une destination. Les dossiers synchronisés (Resilio, pCloud, Nextcloud) peuvent être ajoutés comme dossier local ou partage monté, ainsi que WebDAV, FTPS et SFTP.",
            "Elija un destino. Las carpetas sincronizadas (Resilio, pCloud, Nextcloud) se pueden añadir como carpeta local o recurso montado, además de WebDAV, FTPS y SFTP.",
            "Scegli una destinazione. Le cartelle sincronizzate (Resilio, pCloud, Nextcloud) possono essere aggiunte come cartella locale o condivisione montata, oltre a WebDAV, FTPS e SFTP."
        },

        // Plattform-Services
        ["Der LuxoraView-Thumbnailer wird unter Linux automatisch über das Installationspaket bereitgestellt."] = new[]
        {
            "The LuxoraView thumbnailer is automatically provided by the installation package on Linux.",
            "Le générateur de miniatures LuxoraView est fourni automatiquement par le paquet d’installation sous Linux.",
            "El generador de miniaturas de LuxoraView se incluye automáticamente en el paquete de instalación en Linux.",
            "Il generatore di miniature LuxoraView viene fornito automaticamente dal pacchetto di installazione su Linux."
        },
        ["Vorschau über LuxoraView-Thumbnailer"] = new[]
        {
            "Preview via LuxoraView thumbnailer",
            "Aperçu via le générateur de miniatures LuxoraView",
            "Vista previa mediante el generador de miniaturas de LuxoraView",
            "Anteprima tramite il generatore di miniature LuxoraView"
        },
        ["Vorschau über System-Thumbnailer (optional)"] = new[]
        {
            "Preview via system thumbnailer (optional)",
            "Aperçu via le générateur de miniatures système (optionnel)",
            "Vista previa mediante el generador de miniaturas del sistema (opcional)",
            "Anteprima tramite il generatore di miniature di sistema (opzionale)"
        },
        ["Videovorschau (System-Thumbnailer)"] = new[]
        {
            "Video preview (system thumbnailer)",
            "Aperçu vidéo (générateur de miniatures système)",
            "Vista previa de vídeo (generador de miniaturas del sistema)",
            "Anteprima video (generatore di miniature di sistema)"
        },
        ["System-Vorschau (Dateimanager)"] = new[]
        {
            "System preview (file manager)",
            "Aperçu système (gestionnaire de fichiers)",
            "Vista previa del sistema (gestor de archivos)",
            "Anteprima di sistema (gestore file)"
        },
        ["Ghostscript ist im Flatpak-Paket bereits enthalten."] = new[]
        {
            "Ghostscript is already included in the Flatpak package.",
            "Ghostscript est déjà inclus dans le paquet Flatpak.",
            "Ghostscript ya está incluido en el paquete Flatpak.",
            "Ghostscript è già incluso nel pacchetto Flatpak."
        },
        ["Automatische Installation fehlgeschlagen ({0}).\nBitte installieren Sie Ghostscript manuell:\n{1}"] = new[]
        {
            "Automatic installation failed ({0}).\nPlease install Ghostscript manually:\n{1}",
            "L’installation automatique a échoué ({0}).\nVeuillez installer Ghostscript manuellement :\n{1}",
            "La instalación automática falló ({0}).\nInstale Ghostscript manualmente:\n{1}",
            "Installazione automatica non riuscita ({0}).\nInstalla Ghostscript manualmente:\n{1}"
        },
        ["Bitte installieren Sie Ghostscript über Ihre Paketverwaltung:\n{0}"] = new[]
        {
            "Please install Ghostscript via your package manager:\n{0}",
            "Veuillez installer Ghostscript via votre gestionnaire de paquets :\n{0}",
            "Instale Ghostscript mediante su gestor de paquetes:\n{0}",
            "Installa Ghostscript tramite il gestore pacchetti:\n{0}"
        },
        ["Automatisch (Systemsprachen)"] = new[]
        {
            "Automatic (system languages)",
            "Automatique (langues du système)",
            "Automático (idiomas del sistema)",
            "Automatico (lingue di sistema)"
        },
        ["OCR-Sprachdaten für Tesseract werden über das Flatpak-Paket bzw. das Host-System bereitgestellt."] = new[]
        {
            "OCR language data for Tesseract is provided via the Flatpak package or the host system.",
            "Les données de langue OCR pour Tesseract sont fournies par le paquet Flatpak ou le système hôte.",
            "Los datos de idioma OCR para Tesseract se proporcionan mediante el paquete Flatpak o el sistema anfitrión.",
            "I dati linguistici OCR per Tesseract vengono forniti tramite il pacchetto Flatpak o il sistema host."
        },
        ["Installation nicht vollständig ({0}).\nBitte installieren Sie die Pakete manuell:\n{1}"] = new[]
        {
            "Installation incomplete ({0}).\nPlease install the packages manually:\n{1}",
            "Installation incomplète ({0}).\nVeuillez installer les paquets manuellement :\n{1}",
            "Instalación incompleta ({0}).\nInstale los paquetes manualmente:\n{1}",
            "Installazione incompleta ({0}).\nInstalla i pacchetti manualmente:\n{1}"
        },
        ["Bitte installieren Sie Tesseract und die Sprachpakete über Ihre Paketverwaltung:\n{0}"] = new[]
        {
            "Please install Tesseract and the language packs via your package manager:\n{0}",
            "Veuillez installer Tesseract et les paquets de langue via votre gestionnaire de paquets :\n{0}",
            "Instale Tesseract y los paquetes de idioma mediante su gestor de paquetes:\n{0}",
            "Installa Tesseract e i pacchetti linguistici tramite il gestore pacchetti:\n{0}"
        },
        ["Tesseract OCR ist nicht installiert.\nBitte installieren Sie das Paket „tesseract-ocr“ (inkl. Sprachpakete, z. B. tesseract-ocr-deu)."] = new[]
        {
            "Tesseract OCR is not installed.\nPlease install the “tesseract-ocr” package (including language packs, e.g. tesseract-ocr-eng).",
            "Tesseract OCR n’est pas installé.\nVeuillez installer le paquet « tesseract-ocr » (y compris les paquets de langue, p. ex. tesseract-ocr-fra).",
            "Tesseract OCR no está instalado.\nInstale el paquete «tesseract-ocr» (incluidos los paquetes de idioma, p. ej. tesseract-ocr-spa).",
            "Tesseract OCR non è installato.\nInstalla il pacchetto «tesseract-ocr» (inclusi i pacchetti linguistici, ad es. tesseract-ocr-ita)."
        },
        ["Es ist keine OCR-Sprache installiert.\nBitte installieren Sie mindestens ein Tesseract-Sprachpaket (z. B. tesseract-ocr-deu oder tesseract-ocr-eng)."] = new[]
        {
            "No OCR language is installed.\nPlease install at least one Tesseract language pack (e.g. tesseract-ocr-eng or tesseract-ocr-deu).",
            "Aucune langue OCR n’est installée.\nVeuillez installer au moins un paquet de langue Tesseract (p. ex. tesseract-ocr-fra ou tesseract-ocr-eng).",
            "No hay ningún idioma OCR instalado.\nInstale al menos un paquete de idioma de Tesseract (p. ej. tesseract-ocr-spa o tesseract-ocr-eng).",
            "Nessuna lingua OCR installata.\nInstalla almeno un pacchetto linguistico Tesseract (ad es. tesseract-ocr-ita o tesseract-ocr-eng)."
        },
        ["Tesseract-Fehler: {0}"] = new[] { "Tesseract error: {0}", "Erreur Tesseract : {0}", "Error de Tesseract: {0}", "Errore Tesseract: {0}" },
        ["Scan fehlgeschlagen: {0}"] = new[] { "Scan failed: {0}", "Échec de la numérisation : {0}", "Error al escanear: {0}", "Scansione non riuscita: {0}" },
        ["SANE (scanimage) ist nicht installiert. Bitte installieren Sie „sane-utils“ oder „simple-scan“."] = new[]
        {
            "SANE (scanimage) is not installed. Please install “sane-utils” or “simple-scan”.",
            "SANE (scanimage) n’est pas installé. Veuillez installer « sane-utils » ou « simple-scan ».",
            "SANE (scanimage) no está instalado. Instale «sane-utils» o «simple-scan».",
            "SANE (scanimage) non è installato. Installa «sane-utils» o «simple-scan»."
        },
        ["Kein E-Mail-Programm für .eml-Dateien gefunden."] = new[]
        {
            "No email client found for .eml files.",
            "Aucun client de messagerie trouvé pour les fichiers .eml.",
            "No se encontró ningún cliente de correo para archivos .eml.",
            "Nessun client di posta trovato per i file .eml."
        },
        ["Kein E-Mail-Programm gefunden."] = new[]
        {
            "No email client found.",
            "Aucun client de messagerie trouvé.",
            "No se encontró ningún cliente de correo.",
            "Nessun client di posta trovato."
        },

        // Drucken (CUPS / PDF)
        ["Als PDF speichern …"] = new[] { "Save as PDF …", "Enregistrer en PDF …", "Guardar como PDF …", "Salva come PDF …" },
        ["Als PDF speichern"] = new[] { "Save as PDF", "Enregistrer en PDF", "Guardar como PDF", "Salva come PDF" },
        ["PDF-Dokument"] = new[] { "PDF document", "Document PDF", "Documento PDF", "Documento PDF" },
        ["Farbmodus"] = new[] { "Color mode", "Mode couleur", "Modo de color", "Modalità colore" },
        ["Beidseitig"] = new[] { "Duplex", "Recto verso", "Doble cara", "Fronte/retro" },
        ["Standard"] = new[] { "Default", "Par défaut", "Predeterminado", "Predefinito" },
        ["randlos"] = new[] { "borderless", "sans bordure", "sin bordes", "senza bordi" },
        ["Entwurf"] = new[] { "Draft", "Brouillon", "Borrador", "Bozza" },
        ["Normal"] = new[] { "Normal", "Normal", "Normal", "Normale" },
        ["Hoch"] = new[] { "High", "Élevée", "Alta", "Alta" },
        ["Farbe"] = new[] { "Color", "Couleur", "Color", "Colore" },
        ["Automatisch"] = new[] { "Automatic", "Automatique", "Automático", "Automatico" },
        ["Einseitig"] = new[] { "Single-sided", "Recto seul", "Una cara", "Solo fronte" },
        ["Beidseitig (lange Kante)"] = new[] { "Two-sided (long edge)", "Recto verso (bord long)", "Doble cara (borde largo)", "Fronte/retro (lato lungo)" },
        ["Beidseitig (kurze Kante)"] = new[] { "Two-sided (short edge)", "Recto verso (bord court)", "Doble cara (borde corto)", "Fronte/retro (lato corto)" },
        ["Kein CUPS-Druckdienst gefunden."] = new[]
        {
            "No CUPS print service found.",
            "Aucun service d’impression CUPS trouvé.",
            "No se encontró ningún servicio de impresión CUPS.",
            "Nessun servizio di stampa CUPS trovato."
        },
        ["Kein CUPS-Druckdienst gefunden – als PDF speichern."] = new[]
        {
            "No CUPS print service found – save as PDF.",
            "Aucun service d’impression CUPS trouvé – enregistrer en PDF.",
            "No se encontró ningún servicio de impresión CUPS: guardar como PDF.",
            "Nessun servizio di stampa CUPS trovato – salva come PDF."
        },
        ["Kein Drucker ausgewählt."] = new[] { "No printer selected.", "Aucune imprimante sélectionnée.", "No hay impresora seleccionada.", "Nessuna stampante selezionata." },
        ["Druckdatei nicht gefunden."] = new[] { "Print file not found.", "Fichier d’impression introuvable.", "Archivo de impresión no encontrado.", "File di stampa non trovato." },
        ["CUPS meldete Fehlercode {0}."] = new[] { "CUPS reported error code {0}.", "CUPS a renvoyé le code d’erreur {0}.", "CUPS devolvió el código de error {0}.", "CUPS ha restituito il codice di errore {0}." },
        ["Das PDF-Programm konnte nicht geöffnet werden."] = new[]
        {
            "Could not open the PDF viewer.",
            "Impossible d’ouvrir le lecteur PDF.",
            "No se pudo abrir el visor de PDF.",
            "Impossibile aprire il visualizzatore PDF."
        }
    };
}
