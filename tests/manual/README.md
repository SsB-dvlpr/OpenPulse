# OpenPulse · Canlı bağlantı kesintisi deneyi

Bu deney aynı adrese her 60 saniyede bir GET isteği gönderir. Test Worker’ının internet bağlantısını kestiğinde veritabanı ve panel çalışmaya devam eder. Ana kurulumun monitörleri etkilenmez. Bu yöntem izleyicinin hedefe ulaşamadığı durumu gösterir. Hedef sitenin herkes için kapalı olduğunu kanıtlamaz.

## 1. Deneme ortamını aç

PowerShell’de OpenPulse klasöründen çalıştır. Deneme ortamı zaten açıksa doğrudan ikinci adıma geç.

```powershell
docker compose build
.\tests\manual\outage.ps1 start
```

Test ortamı kendi veritabanını bellekte tutar. Ana uygulamayı `localhost:8080` üzerinden, deneme ortamını `127.0.0.1:18081` üzerinden kullan. Tarayıcı çerezleri aynı makine adının farklı portları arasında paylaşılabilir.

## 2. Ölçümü başlat

1. [Deneme panelinde](http://127.0.0.1:18081/register) geçici bir hesap oluştur veya mevcut deneme hesabına gir.
2. **Settings → Auto-Refresh → Every 15 seconds** seç. Bu ayar yalnızca ekrandaki verilerin ne sıklıkta güncelleneceğini belirler.
3. **Monitors → Add Monitor** ile `Kesinti 60` adında bir monitör oluştur. Adres olarak `https://example.com/`, yöntem olarak `GET`, kontrol aralığı olarak `60`, zaman aşımı olarak `10` kullan. Monitör zaten varsa onu aç.
4. İlk `Up` ve HTTP `200` sonucunu bekle. **Monitors** sekmesini görünür tut. Arka plandaki sekmeler otomatik yenilemeye ara verebilir.

## 3. Bağlantıyı kes

İlk başarılı ölçümden yaklaşık 55 saniye sonra aşağıdaki komutu çalıştır. Tam 60. saniyede kesersen istek senden önce başlamış olabilir. Böyle bir durumda sonraki ölçümü bekle.

```powershell
.\tests\manual\outage.ps1 cut
```

**Pause** düğmesi kontrolleri durdurur. Bu deneyde Worker çalışmaya devam etmeli. Test ortamında tek bir monitör kullan, çünkü komut bu ortamdaki tüm dış hedeflere erişimi keser.

| Ölçüm | Beklenen sonuç |
| --- | --- |
| İlk başarısız kontrol | Monitors listesinde `Down`, ayrıntılarda `1 / 3` |
| İkinci başarısız kontrol | Sayaç `2 / 3`, henüz açık olay yok |
| Üçüncü başarısız kontrol | Incidents listesinde bir `Open` kaydı |
| Bağlantı geri geldikten sonraki ilk HTTP 2xx | Monitör `Up`, olay `Resolved` |

Worker bir sonraki kontrolü önceki isteğin **bitişinden** 60 saniye sonrasına planlar. Bu ortamda Worker zamanı gelen işleri 2 saniyede bir arar. Zaman aşımı ve ekran yenileme süresi de görünür gecikmeye eklenebilir.

## 4. Bağlantıyı geri getir

Incidents ekranında **All** filtresini seç. Aşağıdaki komutu çalıştır ve sayfayı yenilemeden `Resolved` sonucunu bekle.

```powershell
.\tests\manual\outage.ps1 restore
```

## 5. Denemeyi bitir

Sonuçları saklamak için test monitörünü duraklat ve paneli açık bırak. Aşağıdaki komut geçici ortamı ve **sadece denemeye ait hesap ve ölçümleri** kaldırır.

```powershell
.\tests\manual\outage.ps1 stop
```
