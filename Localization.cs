using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
partial class Guard {
    static readonly Lazy<Dictionary<string,string[]>> dictionary=new(Translations);
    internal static string LI(FormattableString de,FormattableString en,FormattableString fr){
        if(locale is "de" or "fr" or "en")return (locale=="de"?de:locale=="fr"?fr:en).ToString();
        try{return string.Format(System.Globalization.CultureInfo.CurrentCulture,Localize(en.Format),en.GetArguments());}
        catch(FormatException){return en.ToString();}
    }
    static string Localize(string english){
        int index=locale switch{"es"=>0,"it"=>1,"tr"=>2,"pl"=>3,_=>-1};
        if(index<0||english==null)return english;
        return dictionary.Value.TryGetValue(english,out var choices)&&!string.IsNullOrEmpty(choices[index])?choices[index]:english;
    }
    static Dictionary<string,string[]> Translations(){
        var values=new Dictionary<string,string[]>(StringComparer.Ordinal);
        void AddText(string en,string es,string it,string tr,string pl)=>values[en]=new[]{es,it,tr,pl};
        AddHelpLocale(AddText);
        AddDetailsLocale(AddText);
        AddInterpolatedLocale(AddText);
        AddFileLocale(AddText);
        AddProtectionLocale(AddText);
        AddHardwareLocale(AddText);
        foreach(var line in CommonWords.Replace("\r","").Split('\n',StringSplitOptions.RemoveEmptyEntries)){
            var a=line.Split('|');
            if(a.Length!=5)throw new InvalidDataException("Translation "+line);
            AddText(a[0],a[1],a[2],a[3],a[4]);
        }
        return values;
    }
    static void VerifyExtraLanguages(){
        foreach(string tag in new[]{"es","it","tr","pl"}){
            var w=new Guard(true,tag);
            if(locale!=tag||names[0]=="Overview"||names[14]=="Settings"||w.ScorePdf().Length<1500)throw new Exception("Language "+tag);
            w.VerifyAssistantLanguage();
            var size=new Size(960,720);w.Fit(size);
            for(int i=0;i<names.Length;i++){
                w.ShowPage(i);w.root.Measure(size);w.root.Arrange(new Rect(size));w.root.UpdateLayout();
                if(w.viewer.ScrollableWidth>0)throw new Exception($"Width {tag} {i}");
                if(i==0||i==14||i==23){
                    var bmp=new RenderTargetBitmap(960,720,96,96,PixelFormats.Pbgra32);
                    bmp.Render(w.root);
                    var img=new PngBitmapEncoder();img.Frames.Add(BitmapFrame.Create(bmp));
                    using var fs=File.Create($"work/{tag}-{i}.png");img.Save(fs);
                }
            }
        }
        locale="de";
    }
    const string CommonWords="""
File|Archivo|File|Dosya|Plik
Scan the file with Defender and run File analysis.|Analiza el archivo con Defender y usa el análisis de archivos.|Controlla il file con Defender e usa Analisi file.|Defender ile tarayın ve dosya analizini çalıştırın.|Przeskanuj plik programem Defender i uruchom analizę plików.
Overview|Resumen|Panoramica|Genel bakış|Przegląd
Virus scan|Análisis antivirus|Scansione antivirus|Virüs taraması|Skanowanie
File integrity|Integridad de archivos|Integrità dei file|Dosya bütünlüğü|Integralność plików
Protection history|Historial de protección|Cronologia protezione|Koruma geçmişi|Historia ochrony
Exclusions|Exclusiones|Esclusioni|Dışlamalar|Wykluczenia
File analysis|Análisis de archivos|Analisi file|Dosya analizi|Analiza plików
Processes|Procesos|Processi|İşlemler|Procesy
Network|Red|Rete|Ağ|Sieć
Startup|Inicio|Avvio|Başlangıç|Autostart
Storage|Almacenamiento|Archiviazione|Depolama|Dyski
Diagnostics|Diagnóstico|Diagnostica|Tanılama|Diagnostyka
Automation & USB|Automatización y USB|Automazione e USB|Otomasyon ve USB|Automatyzacja i USB
Notifications|Notificaciones|Notifiche|Bildirimler|Powiadomienia
Settings|Ajustes|Impostazioni|Ayarlar|Ustawienia
Security check|Revisión de seguridad|Verifica sicurezza|Güvenlik kontrolü|Kontrola zabezpieczeń
Quarantine & alerts|Cuarentena y alertas|Quarantena e avvisi|Karantina ve uyarılar|Kwarantanna i alerty
Web protection|Protección web|Protezione web|Web koruması|Ochrona sieci Web
Hardware|Hardware|Hardware|Donanım|Sprzęt
Gaming mode|Modo de juego|Modalità gioco|Oyun modu|Tryb gry
Apps & drivers|Apps y controladores|App e driver|Uygulamalar ve sürücüler|Aplikacje i sterowniki
Performance|Rendimiento|Prestazioni|Performans|Wydajność
Vault|Caja fuerte|Cassaforte|Kasa|Sejf
Privacy|Privacidad|Privacy|Gizlilik|Prywatność
Windows Security|Seguridad de Windows|Sicurezza di Windows|Windows Güvenliği|Zabezpieczenia Windows
Refresh|Actualizar|Aggiorna|Yenile|Odśwież
Status check|Comprobar estado|Controllo stato|Durum kontrolü|Kontrola stanu
Connecting|Conectando|Connessione|Bağlanıyor|Łączenie
API key|Clave de API|Chiave API|API anahtarı|Klucz API
Dismiss|Ocultar|Nascondi|Gizle|Ukryj
Minimize|Minimizar|Riduci|Simge durumuna küçült|Minimalizuj
Maximize|Maximizar|Ingrandisci|Ekranı kapla|Maksymalizuj
Close|Cerrar|Chiudi|Kapat|Zamknij
Restore|Restaurar|Ripristina|Geri yükle|Przywróć
Quick scan|Análisis rápido|Scansione rapida|Hızlı tarama|Szybkie skanowanie
Loading status|Cargando estado|Caricamento stato|Durum yükleniyor|Wczytywanie stanu
Connecting to Microsoft Defender …|Conectando con Microsoft Defender…|Connessione a Microsoft Defender…|Microsoft Defender’a bağlanılıyor…|Łączenie z Microsoft Defender…
Start quick scan|Análisis rápido|Scansione rapida|Hızlı tara|Skanuj szybko
Desktop widget|Widget de escritorio|Widget desktop|Masaüstü aracı|Widżet pulpitu
Live activity|Actividad en directo|Attività in tempo reale|Canlı etkinlik|Aktywność na żywo
Update signatures|Actualizar firmas|Aggiorna firme|İmzaları güncelle|Aktualizuj sygnatury
Signature update|Actualización de firmas|Aggiornamento firme|İmza güncellemesi|Aktualizacja sygnatur
Protection activity|Actividad de protección|Attività di protezione|Koruma etkinliği|Aktywność ochrony
Virus signatures|Firmas de virus|Firme antivirus|Virüs imzaları|Sygnatury wirusów
Last quick scan|Último análisis rápido|Ultima scansione rapida|Son hızlı tarama|Ostatnie szybkie skanowanie
Last full scan|Último análisis completo|Ultima scansione completa|Son tam tarama|Ostatnie pełne skanowanie
Select|Elegir|Seleziona|Seç|Wybierz
Start|Iniciar|Avvia|Başlat|Rozpocznij
select|elegir|seleziona|seç|wybierz
start|iniciar|avvia|başlat|rozpocznij
Full scan|Análisis completo|Scansione completa|Tam tarama|Pełne skanowanie
Start a full scan?|¿Iniciar el análisis completo?|Avviare la scansione completa?|Tam tarama başlatılsın mı?|Rozpocząć pełne skanowanie?
Single file|Archivo individual|File singolo|Tek dosya|Pojedynczy plik
Checks one file on this device.|Comprueba un archivo del equipo.|Controlla un file sul dispositivo.|Bu cihazdaki bir dosyayı kontrol eder.|Sprawdza jeden plik na urządzeniu.
File scan|Análisis de archivo|Scansione file|Dosya taraması|Skanowanie pliku
Folder|Carpeta|Cartella|Klasör|Folder
Checks a selected folder.|Comprueba una carpeta elegida.|Controlla la cartella scelta.|Seçili klasörü kontrol eder.|Sprawdza wybrany folder.
Folder scan|Análisis de carpeta|Scansione cartella|Klasör taraması|Skanowanie folderu
Recent detections|Detecciones recientes|Rilevamenti recenti|Son algılamalar|Ostatnie wykrycia
Load detections|Cargar detecciones|Carica rilevamenti|Algılamaları yükle|Wczytaj wykrycia
History|Historial|Cronologia|Geçmiş|Historia
Quarantine and history ↗|Cuarentena e historial ↗|Quarantena e cronologia ↗|Karantina ve geçmiş ↗|Kwarantanna i historia ↗
Defender canceled the operation.|Defender canceló la operación.|Defender ha annullato l’operazione.|Defender işlemi iptal etti.|Defender anulował operację.
Action successful|Acción correcta|Operazione riuscita|İşlem başarılı|Operacja udana
Yes|Sí|Sì|Evet|Tak
No|No|No|Hayır|Nie
No data|Sin datos|Nessun dato|Veri yok|Brak danych
Active threats|Amenazas activas|Minacce attive|Etkin tehditler|Aktywne zagrożenia
Defender reports active threats|Defender informa de amenazas activas|Defender segnala minacce attive|Defender etkin tehdit bildiriyor|Defender zgłasza aktywne zagrożenia
Real-time protection on|Protección en tiempo real activa|Protezione in tempo reale attiva|Gerçek zamanlı koruma açık|Ochrona w czasie rzeczywistym aktywna
Check protection|Revisa la protección|Verifica la protezione|Korumayı denetle|Sprawdź ochronę
Antivirus is turned off.|Antivirus desactivado.|Antivirus disattivato.|Antivirüs kapalı.|Antywirus jest wyłączony.
Real-time protection is turned off.|Protección en tiempo real desactivada.|Protezione in tempo reale disattivata.|Gerçek zamanlı koruma kapalı.|Ochrona w czasie rzeczywistym jest wyłączona.
Signatures are out of date.|Firmas desactualizadas.|Firme obsolete.|İmzalar eski.|Sygnatury są nieaktualne.
Time unknown|Hora desconocida|Ora sconosciuta|Saat bilinmiyor|Czas nieznany
As of  |A las  |Alle  |Saat  |Stan na  
Defender returned no entries.|Defender no devolvió resultados.|Nessun dato da Defender.|Defender kayıt döndürmedi.|Defender nie zwrócił wpisów.
 completed.| completado.| completato.| tamamlandı.| zakończono.
Scan completed|Análisis terminado|Scansione completata|Tarama tamamlandı|Skanowanie zakończone
 · Check detections in Defender history.| · Revisa el historial de Defender.| · Controlla la cronologia di Defender.| · Defender geçmişine bakın.| · Sprawdź historię Defender.
Unknown status|Estado desconocido|Stato sconosciuto|Durum bilinmiyor|Nieznany stan
Scan failed|Error de análisis|Scansione non riuscita|Tarama başarısız|Błąd skanowania
Disconnected|Sin conexión|Disconnesso|Bağlantı yok|Rozłączono
 failed. | falló. | non riuscito. | başarısız. | nie powiodło się. 
Please reopen Guard.|Vuelve a abrir Guard.|Riapri Guard.|Guard’ı yeniden açın.|Otwórz ponownie Guard.
Could not save your settings or history.|No se pudieron guardar los ajustes o el historial.|Salvataggio di impostazioni o cronologia non riuscito.|Ayarlar veya geçmiş kaydedilemedi.|Nie udało się zapisać ustawień lub historii.
On|Sí|Sì|Açık|Tak
Off|No|No|Kapalı|Nie
Appearance|Apariencia|Aspetto|Görünüm|Wygląd
Light theme|Tema claro|Tema chiaro|Açık tema|Jasny motyw
Turn off to use the dark theme.|Desactívalo para usar el tema oscuro.|Disattiva per il tema scuro.|Koyu tema için kapatın.|Wyłącz, aby użyć ciemnego motywu.
Accent color|Color de acento|Colore principale|Vurgu rengi|Kolor akcentu
Mint|Menta|Menta|Nane|Miętowy
Blue|Azul|Blu|Mavi|Niebieski
Purple|Morado|Viola|Mor|Fioletowy
Pink|Rosa|Rosa|Pembe|Różowy
Orange|Naranja|Arancione|Turuncu|Pomarańczowy
Animations|Animaciones|Animazioni|Animasyonlar|Animacje
Animate the shield and page transitions.|Animar el escudo y las transiciones.|Anima scudo e transizioni.|Kalkan ve geçişleri canlandır.|Animuj tarczę i przejścia.
In the background|En segundo plano|In background|Arka planda|W tle
Minimize to the system tray|Minimizar a la bandeja del sistema|Riduci nell’area di notifica|Sistem tepsisine küçült|Minimalizuj do zasobnika
Windows notifications|Notificaciones de Windows|Notifiche Windows|Windows bildirimleri|Powiadomienia Windows
Open Guard|Abrir Guard|Apri Guard|Guard’ı aç|Otwórz Guard
Exit|Salir|Esci|Çıkış|Wyjdź
Language|Idioma|Lingua|Dil|Język
Restart Guard|Reiniciar Guard|Riavvia Guard|Guard’ı yeniden başlat|Uruchom Guard ponownie
Wait for the current check to finish.|Espera a que termine el análisis.|Attendi la fine del controllo.|Kontrolün bitmesini bekleyin.|Poczekaj na koniec kontroli.
Custom color|Color propio|Altro colore|Özel renk|Własny kolor
Background & desktop|Fondo y escritorio|Sfondo e desktop|Arka plan ve masaüstü|Tło i pulpit
Choose picture|Elegir imagen|Scegli immagine|Resim seç|Wybierz obraz
Default|Predeterminado|Predefinito|Varsayılan|Domyślny
Processor|Procesador|Processore|İşlemci|Procesor
Memory|Memoria|Memoria|Bellek|Pamięć
Usage over the last minute|Uso en el último minuto|Utilizzo nell’ultimo minuto|Son dakika kullanımı|Użycie w ostatniej minucie
Open notifications|Ver notificaciones|Apri notifiche|Bildirimleri aç|Otwórz powiadomienia
Clear|Borrar|Cancella|Temizle|Wyczyść
Scan history|Historial de análisis|Cronologia scansioni|Tarama geçmişi|Historia skanowania
No scans recorded in Guard yet.|Aún no hay análisis registrados.|Nessuna scansione registrata.|Henüz tarama kaydı yok.|Brak zapisanych skanowań.
No notifications yet.|Sin notificaciones.|Nessuna notifica.|Henüz bildirim yok.|Brak powiadomień.
Stored on this PC   ·   |Guardado en este PC   ·   |Su questo PC   ·   |Bu bilgisayarda   ·   |Na tym komputerze   ·   
 entries| entradas| voci| kayıt| wpisów
Show more|Ver más|Mostra altro|Daha fazla göster|Pokaż więcej
Antivirus|Antivirus|Antivirus|Antivirüs|Antywirus
Real-time protection|Protección en tiempo real|Protezione in tempo reale|Gerçek zamanlı koruma|Ochrona w czasie rzeczywistym
Review the real-time protection settings.|Comprueba la protección en tiempo real.|Controlla la protezione in tempo reale.|Gerçek zamanlı korumayı kontrol edin.|Sprawdź ochronę w czasie rzeczywistym.
Up-to-date signatures|Firmas actualizadas|Firme aggiornate|Güncel imzalar|Aktualne sygnatury
Update the signatures from Overview.|Actualiza las firmas en Resumen.|Aggiorna le firme nella panoramica.|Genel bakışta imzaları güncelleyin.|Aktualizuj sygnatury w przeglądzie.
No active detections|Sin detecciones activas|Nessuna minaccia attiva|Etkin tehdit yok|Brak aktywnych zagrożeń
Firewall in every profile|Cortafuegos en todos los perfiles|Firewall in tutti i profili|Tüm profillerde güvenlik duvarı|Zapora we wszystkich profilach
Controlled folder access|Acceso controlado a carpetas|Accesso controllato alle cartelle|Denetimli klasör erişimi|Kontrolowany dostęp do folderów
Passed|Correcto|Superato|Başarılı|Zaliczono
Review|Revisar|Verifica|İncele|Sprawdź
Unknown|Desconocido|Sconosciuto|Bilinmiyor|Nieznany
Windows did not return a value.|Windows no dio ningún valor.|Windows non ha fornito un valore.|Windows değer vermedi.|Brak wartości z systemu.
No measurements yet|Sin mediciones|Nessuna misurazione|Ölçüm yok|Brak pomiarów
values available|valores disponibles|valori disponibili|değer mevcut|dostępnych wartości
Score|Puntos|Punti|Puan|Wynik
Save PDF|Guardar PDF|Salva PDF|PDF kaydet|Zapisz PDF
PDF saved.|PDF guardado.|PDF salvato.|PDF kaydedildi.|Zapisano PDF.
Preview|Vista previa|Anteprima|Önizleme|Podgląd
Status not queried|Estado sin consultar|Stato non richiesto|Durum sorgulanmadı|Nie sprawdzono stanu
Offline preview · Defender not queried|Vista previa sin consultar Defender|Anteprima senza interrogare Defender|Çevrimdışı önizleme · Defender sorgulanmadı|Podgląd offline · Bez zapytania do Defender
Guard updates|Actualizaciones de Guard|Aggiornamenti Guard|Guard güncellemeleri|Aktualizacje Guard
Save and check|Guardar y comprobar|Salva e verifica|Kaydet ve kontrol et|Zapisz i sprawdź
Disable|Desactivar|Disattiva|Devre dışı bırak|Wyłącz
Ready|Listo|Pronto|Hazır|Gotowe
Off · No update source configured|Sin fuente de actualización|Nessuna fonte di aggiornamenti|Güncelleme kaynağı yok|Brak źródła aktualizacji
Checking version …|Comprobando versión…|Verifica versione…|Sürüm denetleniyor…|Sprawdzanie wersji…
Source reports Guard |La fuente indica Guard |La fonte indica Guard |Bildirilen sürüm Guard |Źródło podaje Guard 
No newer version reported.|Sin versión más reciente.|Nessuna versione più recente.|Daha yeni sürüm yok.|Brak nowszej wersji.
Select a local WAV up to 4 MiB.|Elige un WAV local de hasta 4 MiB.|Scegli un WAV locale fino a 4 MiB.|En fazla 4 MiB yerel WAV seçin.|Wybierz lokalny WAV do 4 MiB.
Protection status|Estado de protección|Stato protezione|Koruma durumu|Stan ochrony
Quick access|Acceso rápido|Accesso rapido|Hızlı erişim|Szybki dostęp
Show|Mostrar|Mostra|Göster|Pokaż
Hide|Ocultar|Nascondi|Gizle|Ukryj
Up to eight shortcuts|Hasta ocho accesos directos|Fino a otto collegamenti|En fazla sekiz kısayol|Do ośmiu skrótów
Profile and sound|Perfil y sonido|Profilo e suono|Profil ve ses|Profil i dźwięk
Save name|Guardar nombre|Salva nome|Adı kaydet|Zapisz nazwę
Display name|Nombre visible|Nome visualizzato|Görünen ad|Nazwa profilu
Profile picture|Foto de perfil|Immagine profilo|Profil resmi|Zdjęcie profilowe
Cannot read image.|No se pudo leer la imagen.|Immagine illeggibile.|Görüntü okunamadı.|Nie można odczytać obrazu.
Clear profile|Borrar perfil|Azzera profilo|Profili temizle|Wyczyść profil
Choose alert sound|Elegir sonido|Scegli suono|Uyarı sesi seç|Wybierz dźwięk
Disable sound|Desactivar sonido|Disattiva suono|Sesi kapat|Wyłącz dźwięk
Customize overview|Personalizar resumen|Personalizza panoramica|Genel bakışı özelleştir|Dostosuj przegląd
Link or offline file|Enlace o archivo sin conexión|Collegamento o file offline|Bağlantı veya çevrimdışı dosya|Łącze lub plik offline
Checksum mismatch.|La suma no coincide.|Checksum diverso.|Sağlama toplamı farklı.|Błędna suma kontrolna.
No files found.|No hay archivos.|Nessun file trovato.|Dosya bulunamadı.|Brak plików.
Folder backup|Copia de carpeta|Backup cartella|Klasör yedeği|Kopia folderu
Choose Guard backup folder|Elige una copia de Guard|Scegli la cartella di backup Guard|Guard yedek klasörünü seç|Wybierz kopię Guard
Choose source folder|Elige la carpeta de origen|Scegli cartella di origine|Kaynak klasör seç|Wybierz folder źródłowy
Not a Guard backup.|Copia de Guard no válida.|Backup Guard non valido.|Geçersiz Guard yedeği.|Nieprawidłowa kopia Guard.
Choose destination|Elige el destino|Scegli destinazione|Hedef seç|Wybierz cel
Copy to a new subfolder?|¿Copiar a una nueva subcarpeta?|Copiare in una nuova sottocartella?|Yeni bir alt klasöre kopyalansın mı?|Skopiować do nowego podfolderu?
Copying …|Copiando…|Copia in corso…|Kopyalanıyor…|Kopiowanie…
Cancelled.|Cancelado.|Annullato.|İptal edildi.|Anulowano.
Back up folder|Crear copia|Crea backup|Klasörü yedekle|Utwórz kopię
Restore a copy|Restaurar una copia|Ripristina una copia|Kopyayı geri yükle|Przywróć kopię
Cancel|Cancelar|Annulla|İptal|Anuluj
Windows recovery|Recuperación de Windows|Ripristino Windows|Windows kurtarma|Odzyskiwanie Windows
Show points|Ver puntos|Mostra punti|Noktaları göster|Pokaż punkty
No entries.|Sin entradas.|Nessuna voce.|Kayıt yok.|Brak wpisów.
Open Windows recovery to view the points.|Abre Recuperación de Windows para ver los puntos.|Apri Ripristino Windows per vedere i punti.|Noktalar için Windows Kurtarma’yı açın.|Otwórz odzyskiwanie Windows, aby zobaczyć punkty.
Create point|Crear punto|Crea punto|Nokta oluştur|Utwórz punkt
Create a Windows restore point now?|¿Crear un punto de restauración de Windows?|Creare un punto di ripristino Windows?|Windows geri yükleme noktası oluşturulsun mu?|Utworzyć punkt przywracania Windows?
Restore point created.|Punto creado.|Punto creato.|Nokta oluşturuldu.|Utworzono punkt.
Manage in Windows ↗|Gestionar en Windows ↗|Gestisci in Windows ↗|Windows’ta yönet ↗|Zarządzaj w Windows ↗
No matching events.|No hay eventos coincidentes.|Nessun evento corrispondente.|Eşleşen olay yok.|Brak pasujących zdarzeń.
Security events|Eventos de seguridad|Eventi di sicurezza|Güvenlik olayları|Zdarzenia zabezpieczeń
Search events|Buscar eventos|Cerca eventi|Olaylarda ara|Szukaj zdarzeń
All|Todos|Tutti|Tümü|Wszystkie
Scans|Análisis|Scansioni|Taramalar|Skanowania
Clear search|Limpiar búsqueda|Cancella ricerca|Aramayı temizle|Wyczyść wyszukiwanie
Daily report saved|Informe diario guardado|Rapporto giornaliero salvato|Günlük rapor kaydedildi|Zapisano raport dzienny
Daily report could not be saved.|No se guardó el informe diario.|Rapporto non salvato.|Günlük rapor kaydedilemedi.|Nie zapisano raportu.
Reports and Windows Update|Informes y Windows Update|Rapporti e Windows Update|Raporlar ve Windows Update|Raporty i Windows Update
Daily PDF report|Informe PDF diario|Rapporto PDF giornaliero|Günlük PDF raporu|Codzienny raport PDF
PDF folder|Carpeta de PDF|Cartella PDF|PDF klasörü|Folder PDF
Windows Update ↗|Windows Update ↗|Windows Update ↗|Windows Update ↗|Windows Update ↗
Check pending updates|Buscar actualizaciones pendientes|Verifica aggiornamenti in attesa|Bekleyen güncellemeleri denetle|Sprawdź aktualizacje
No data available. Open Windows Update.|Sin datos. Abre Windows Update.|Dati assenti. Apri Windows Update.|Veri yok. Windows Update’i açın.|Brak danych. Otwórz Windows Update.
Result|Resultado|Risultato|Sonuç|Wynik
Points|Puntos|Punti|Puan|Punkty
The language changes the next time you open Guard.|El idioma se aplicará al reiniciar Guard.|La lingua cambierà al riavvio di Guard.|Dil, Guard yeniden açıldığında değişir.|Język zmieni się po ponownym otwarciu Guard.
Additional languages use English for some details.|Algunos detalles se muestran en inglés.|Alcuni dettagli sono in inglese.|Bazı ayrıntılar İngilizce gösterilir.|Niektóre szczegóły wyświetlają się po angielsku.
Restart Guard now? Unsaved input will be lost.|¿Reiniciar Guard? Se perderán los cambios sin guardar.|Riavviare Guard? I dati non salvati andranno persi.|Guard yeniden başlatılsın mı? Kaydedilmemiş veriler kaybolur.|Uruchomić Guard ponownie? Niezapisane dane zostaną utracone.
""";
}
