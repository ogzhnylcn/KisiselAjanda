# Kişisel Ajanda (Windows Masaüstü Uygulaması)

Notlar, proje fikirleri, renklendirmeli kod arşivi, yapılacaklar listeleri, tamamlanan projeler için periyodik bakım takibi ve abonelik/fatura hatırlatıcılarını tek çatıda toplayan hafif, offline-first Windows (C# + WPF + SQLite) masaüstü uygulaması.

## Özellikler
- **Chrome Tarzı Sekme Çubuğu:** En solda kapatılamayan sabit **Dashboard** sekmesi; açılıp kapanan not, kategori, ödeme, şablon, çöp kutusu ve ayar sekmeleri (`Ctrl + W` / orta tıkla kapat, `Ctrl + Shift + T` son kapatılanı geri aç).
- **VS Code Tarzı 4 Katmanlı Sol Ağaç:** Tek tıkla klasör genişlet/daralt, çift tıkla kategori sekmesini aç (Liste / Kart görünümü), sürükle-bırak taşıma, sabitleme (Pin), **`Kategorize Edilmemiş`** grubu, duruma göre sıralama, `Ctrl + B` ile animasyonlu gizle/aç.
- **Serbest 2D Sürükle-Bırak & Boyutlandırılabilir Not Editörü:** Metin, tik atılabilir Yapılacaklar Listesi, dil etiketli & renklendirmeli + tek tıkla kopyalanabilir Kod Bloğu, `Ctrl + V` ile doğrudan `Media/` klasörüne görsel yapıştırma. Her bloğu tutamacından tutup sayfada istediğin `(X, Y)` noktasına sürükleyebilir ve kenar/köşelerinden boyutlandırabilirsin.
- **Durum & Periyodik Proje Bakımı:** 6 seviyeli durum önceliği (`Devam Ediyor` → `Bakımda / Güncelleniyor` → `Fikir Aşamasında` → `İleri Tarihe Taşındı` → `Tamamlandı` → `İptal`). Tamamlanan projelerde periyodik bakım sayacı + Dashboard'da tek tıkla **✓ Güncel** / **Güncelleme Gerekli** aksiyonları.
- **Ödemeler & Abonelikler:** Aylık, yıllık ve tek seferlik takip; aylık toplam hesaplama ve tek tıkla **Ödendi ✓** (tekrarlı ödemeleri otomatik sonraki döneme öteler).
- **Arka Plan, Yedekleme & Otomatik Güncelleme:** Sistem tepsisine küçülme, Windows başlangıç entegrasyonu + açılış ekranı (Splash), Windows bildirimleri, 30 günlük Çöp Kutusu, otomatik günlük yerel SQLite yedeği, tek tıkla **Google Drive (`appDataFolder`)** yedeklemesi ve **GitHub Releases** üzerinden tek tıkla otomatik güncelleme.

## Kısayollar
- `Ctrl + F` / `Ctrl + K`: Genel arama ve hızlı komut paleti (başlıklar, içerikler ve kod blokları dahil)
- `Ctrl + N`: Yeni not taslağı aç
- `Ctrl + B`: Sol menüyü animasyonlu gizle / göster
- `Ctrl + W` (veya sekme üstü orta tık): Aktif sekmeyi kapat
- `Ctrl + Shift + T`: Son kapatılan sekmeyi geri aç
- `Ctrl + V` (not editöründe): Kopyalanan ekran görüntüsünü doğrudan görsel bloğu olarak yapıştır

## Yeni Sürüm Setup.exe Üretme ve GitHub'da Yayınlama
Yeni bir güncelleme çıkacağınız zaman tek komut yeterlidir:
```powershell
.\build-release.ps1 -Version 1.1.0
```
Bu komut `release\KisiselAjanda-Setup-1.1.0.exe` (tam bağımsız, .NET gerektirmeyen) kurulum dosyasını üretir.
Ardından https://github.com/ogzhnylcn/KisiselAjanda/releases/new sayfasında:
1. **Tag:** `v1.1.0` yazın
2. **Release title:** `Kişisel Ajanda v1.1.0` yazıp değişiklik notlarını ekleyin
3. `release\KisiselAjanda-Setup-1.1.0.exe` dosyasını sürükleyip bırakın ve **Publish release** deyin.

Kurulu uygulamanız bir sonraki açılışta yeni sürümü otomatik algılayıp alt çubukta **`⬆ Yeni güncelleme mevcut`** butonunu gösterir!
