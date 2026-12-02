# Overtext

*Oyun altyazı çevirmeni*

Ekrandaki İngilizce yazıyı (oyun altyazısı, video, program) okur, Türkçeye çevirir ve ekranın üstünde altyazı olarak gösterir.
Ücretsizdir, hesap ya da anahtar gerektirmez.

## Nasıl çalışır
1. Seçtiğiniz ekran alanının görüntüsü yarım saniyede bir alınır.
2. Windows'un kendi metin tanıması (OCR) yazıyı okur. Bu kısım bilgisayarınızda yapılır.
3. Metin ücretsiz Google Çeviri (ya da isteğe bağlı Gemini yapay zekâ) ile çevrilir. Bunun için internet gerekir.
4. Çeviri, tıklamaları engellemeyen ve her zaman en üstte duran bir pencerede gösterilir.

## Kurulum
1. `Overtext-Kurulum-1.3.0.exe` dosyasını çift tıklayın. Yönetici izni istemez.
2. "Windows bilgisayarınızı korudu" uyarısı çıkarsa **Ek bilgi → Yine de çalıştır**'a basın
   (program dijital olarak imzalanmadığı için çıkar).
3. Sihirbazı izleyin. Overtext Başlat menüsüne (isterseniz masaüstüne de) eklenir.
4. Bilgisayarda .NET Masaüstü Çalışma Zamanı ya da WebView2 eksikse kurulum bunu söyler ve indirme sayfasını açar.

Kaldırmak için: **Ayarlar → Uygulamalar → Overtext → Kaldır**. Kaldırırken ayarlarınızın silinip silinmeyeceği sorulur.

## Yenilikler (1.3)
- **Kurulum programı:** Türkçe sihirbaz, Başlat menüsü ve masaüstü kısayolu, Uygulamalar listesinden kaldırma
- **Otomatik güncelleme:** Yeni sürüm çıkınca bildirim gelir; tek tıkla indirilir, kurulur ve Overtext yeniden açılır
- Sol üstteki sürüm yazısına tıklayınca "Hakkında ve güncellemeler" penceresi açılır
- .NET 9 ve sonraki sürümlerle de çalışır

## Yenilikler (1.2)
- Yeni ikon: retro piksel oyun kolu ve üstünde "TR" yazan piksel konuşma balonu
- Görev çubuğu için 16 piksellik ikon tek tek piksel olarak çizildi (bulanık değil, keskin)

## Yenilikler (1.1)
- Uygulamanın yeni adı: **Overtext** (yazının üstüne yazı)
- Ayarlarınız, oyunlarınız ve sözlükleriniz aynen korunur

## Yenilikler (1.0)
- **Yepyeni arayüz:** tam ekran açılan, modern, koyu/açık temalı tasarım
- Ana sayfada durum, büyük Başlat düğmesi, özet kartları ve son çeviriler tablosu
- Görünüm sayfasında ayarlar değiştikçe güncellenen canlı altyazı önizlemesi
- Oyun seçimi her sayfada üst çubukta; Sözlük kendi sayfasına taşındı
- Arayüz Microsoft Edge WebView2 ile çizilir (Windows 11'de ve güncel Windows 10'da zaten yüklüdür;
  yoksa uygulama indirme bağlantısını gösterir)

## Yenilikler (0.9)
- Konuşmacı adının cümlenin sonuna eklenmesi düzeltildi: okunan satırlar artık ekrandaki yerlerine göre (yukarıdan aşağıya, soldan sağa) sıralanıyor
- Ad altyazının altında/sonunda olsa da tanınıyor ("...great news: Stranger" → "YABANCI: ...")

## Yenilikler (0.8)
- Cümlelerin yanlışlıkla ikiye bölünmesi düzeltildi: "Hey Enzo / where were you?" gibi satırlar artık konuşmacı adı sanılmıyor
- Yeni ayar: "Ayrı satırdaki adları da tanı" (Çeviri ve sözlük sayfası); sorun sürerse kapatılabilir

## Yenilikler (0.7)
- **Oyun profilleri:** Ana sayfada "Oynadığım oyun" bölümünden oyununuzu ekleyin/seçin
- Her oyunun **kendi sözlüğü** var (yalnızca o oyunda geçerli); genel sözlük tüm oyunlarda geçerli kalır
- Her oyunun **altyazı alanı ve ek alanları** ayrı saklanır; oyun değiştirince alanlar kendiliğinden gelir

## Yenilikler (0.6)
- Gemini varsayılan olarak daha güçlü **Flash** modelini kullanıyor (seçenekler: Hızlı / Kaliteli / En kaliteli)
- Gemini'ye oyun altyazısı çevirmeni gibi davranması söyleniyor: doğal konuşma dili, deyimler, sen/siz ayrımı
- **Oyunun adı** kutusu: Gemini oyunun karakterlerini ve terimlerini tanır
- **Karşılaştır:** aynı cümleyi Google ve Gemini ile yan yana çevirin
- Son çeviriler listesinde her satırın hangi motorla çevrildiği yazıyor; Gemini kullanılamıyorsa nedeni durum satırında görünüyor

## Yenilikler (0.5)
- **Daha hızlı:** Nokta, ünlem ya da soru işaretiyle biten altyazılar beklemeden hemen çevrilir; diğerlerinin çevirisi beklerken önceden hazırlanır
- **Kayıtlı çeviriler:** Çeviriler bilgisayara kaydedilir, tekrar eden cümleler ve menüler internete gitmeden anında gelir
- **Gemini yapay zekâ çevirisi (isteğe bağlı):** Çok daha doğal Türkçe, önceki cümleleri bağlam olarak kullanır.
  Ücretsiz anahtar: Çeviri ve sözlük → Anahtar al. Sınır dolarsa kendiliğinden Google Çeviri'ye geçer.
  Anahtar bilgisayarınızda Windows şifrelemesiyle saklanır.

## Yenilikler (0.4)
- Konuşmacı adları artık her biçimde ayrılıyor: "Stranger: ...", "STRANGER ...", ayrı satırdaki ad, OCR'nin ";" okuduğu iki nokta
- Yeni ayar (Çeviri ve sözlük → Konuşmacı adı): Çevir (Stranger → Yabancı) / Olduğu gibi bırak / Gösterme

## Yenilikler (0.3)
- **Otomatik ek alanlar:** "Otomatik" işaretli ek alanlar Başlat'a basınca sürekli izlenir. Yazı çıkınca kendiliğinden
  çevrilir, yazı değişince güncellenir, yazı kaybolunca çeviri de kaybolur. Üç alan aynı anda çevrilebilir.
- Otomatik alanda kısayol (Ctrl+Shift+1/2/3) o alanın çevirisini gizler / tekrar gösterir.
- Altyazı alanı seçmeden yalnızca ek alanlarla da çalışabilir.

## Yenilikler (0.2)
- Yeni arayüz: koyu ve açık tema, sol menülü sayfalar
- **Ek alanlar:** 3 alan seçip (menü, görev, eşya yazıları) Ctrl+Shift+1/2/3 ile bir kez çevirin; çeviri her satırın üstüne yazılır
- **Serbest alan:** Ctrl+Shift+5'e basın, istediğiniz yeri çizin ve çevirin
- Konuşmacı adları ayrılıyor ("MARCUS: ..." satırında isim çevrilmiyor), "- ..." konuşmaları ayrı satırlara yazılıyor
- **Sözlük:** "Health Potion = Can İksiri" gibi kendi çevirilerinizi yazın
- Altyazı görünümü: yazı tipi, renk, kenar çizgisi, arka plan rengi/koyuluğu, en fazla genişlik
- Altyazıyı fareyle sürükleyip istediğiniz yere koyabilirsiniz
- Tüm kısayollar değiştirilebilir

## Kullanım
1. Oyunu ya da videoyu açın ve altyazıları açık tutun.
2. **Altyazı alanını seç**'e basın ve fareyle altyazının çıktığı bölgenin çevresine bir dikdörtgen çizin.
   Alanı biraz geniş tutun ama ekranın yarısını seçmeyin.
3. **Başlat**'a basın. Oyundayken **Ctrl + Shift + 9** ile başlatıp durdurabilirsiniz.
4. **Önizleme** düğmesiyle yazı boyutunu ve arka planı ayarlayabilirsiniz.

## İpuçları
- Oyunu **"Kenarlıksız pencere" (Borderless) ya da "Pencereli"** modda çalıştırın. Tam ekran (Exclusive Fullscreen)
  modda Windows hiçbir pencereyi oyunun üstünde gösteremez.
- **PS5 için:** Sony'nin ücretsiz *PS Remote Play* uygulamasıyla oyunu bilgisayarda açıp altyazı alanını o pencerede seçin.
- Altyazıyı büyük ve arka planlı olacak şekilde ayarlamak, oyunda okumayı kolaylaştırır.
- "Windows metin tanıma bulunamadı" hatası alırsanız: **Ayarlar → Saat ve dil → Dil ve bölge → Dil ekle →
  English (United States)** dilini ekleyip uygulamayı yeniden açın.

## Gizlilik
Ekran görüntüsü internete gönderilmez. Yalnızca okunan İngilizce metin çeviri için Google'a (Google Çeviri ya da Gemini) veya MyMemory'ye gönderilir.

## Geliştirici notu
Kaynak kod `src/` klasöründedir (C#, .NET 8, Windows Forms). Derlemek için:
`dotnet publish src -c Release -o publish`
