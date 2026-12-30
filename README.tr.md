# Multi Profile for Claude

[English](README.md)

Ortak bilgisayarlar için ayrı Claude masaüstü profilleri.

Bazı iş yerlerinde vardiyalı çalışılır ve herkesin kendi bilgisayarı olmaz, aynı bilgisayar elden ele geçer. Bu küçük Windows uygulaması herkese kendi oturumu, sohbetleri ve ayarlarıyla ayrı bir Claude profili verir. Vardiya değişince kimsenin oturumu kapatması gerekmez. Her profil PIN ile kilitlenebilir.

> **Resmi değildir.** Kodpen tarafından yapıldı. Anthropic tarafından yapılmadı, onaylanmadı ve desteklenmiyor. Claude, Anthropic'in ticari markasıdır.
> Herkesin kendi Claude hesabı olmalı ve yalnızca onu kullanmalı. [Anthropic'in koşullarına](https://www.anthropic.com/legal/consumer-terms) uymak kullanıcının sorumluluğundadır.

![Üç örnek profille panel](docs/tr-panel.png)

## Neler yapar

- Herkese ayrı bir profil verir. Oturum, sohbetler ve Claude Code ayarları ayrıdır
- PIN koyduysan, kapalı bir profil bu uygulamadan açılırken PIN sorar
- Birden fazla profili aynı anda açık tutabilir, örneğin vardiyalar çakıştığında
- Her profilin 5 saatlik ve haftalık kullanımını, yenilenme zamanını ve planını gösterir
- Kota azalınca veya yenilenince haber verir, müsait olan profili söyler
- Küçük görünümde her profil tek satırdır
- Seçtiğin profilleri birlikte açar, istersen Windows açılınca da
- Açık Claude pencerelerini yan yana dizer
- Ctrl+Alt+F1, F2… ile profil açar
- İzin verirsen profil adını Claude'un saatin yanındaki simgesine, pencere başlığına ve alt bardaki düğmesine yazar
- Türkçe ve İngilizce

## Vardiya biterken

Ayrılırken Claude'undan çık. PIN yalnızca profil kapalıyken sorulur, penceresi açık kalan profilde sorulmaz. Profilin Windows'a kurulu olan Claude ise Başlat menüsünden de açılabilir, orada PIN sorulmaz. PIN'in işe yaraması için herkese bu uygulamadan eklenen bir profil ver.

![Küçük görünüm](docs/tr-compact.png)

## Kurulum

Windows 10 ya da 11 (64 bit) ve [Windows için Claude](https://claude.com/download) gerekir. [Releases](../../releases) sayfasından birini indir:

| Dosya | Ne yapar |
|---|---|
| `MultiProfileForClaude-Setup.exe` | Uygulamayı Windows kullanıcına kurar, Başlat menüsüne ve yüklü uygulamalar listesine ekler, eski sürümü günceller. Yönetici izni istemez. |
| `MultiProfileForClaude-Portable.exe` | Kurulumsuz çalışır. Kalıcı bir klasöre koy. |

Açılınca simgesi saatin yanında çıkar. İkisi de profilleri kullanıcı klasöründeki `ClaudeProfiles` klasöründe tutar, yani birinden diğerine geçebilirsin. Portable, kurulumsuz demektir: profiller ve oturumlar dosyayla birlikte başka bilgisayara taşınmaz.

Dosyalar imzalı değildir, bu yüzden Windows SmartScreen uyarı verebilir. İstersen kendin derleyebilirsin.

Kaldırmak için Windows Ayarlar > Uygulamalar > Yüklü uygulamalar'ı kullan.

## Derleme

Ek kurulum gerekmez, Windows'la gelen C# derleyicisini kullanır.

```powershell
powershell -ExecutionPolicy Bypass -File .\derle.ps1
```

İki dosya da `cikti` klasörüne yazılır.

Testleri çalıştırmak için:

```powershell
powershell -ExecutionPolicy Bypass -File .\derle.ps1 -Test
```

## Gizlilik

Uygulamanın sunucusu, kullanım ölçümü ya da reklamı yoktur, kendisi internete bağlanmaz.

**Yalnızca bilgisayarında okudukları:** Claude'un yerel kullanım geçmişi dosyası, Claude'un saatin yanındaki menüsünün yazısı (menüyü kısa süre açar, hiçbir şeye tıklamadan kapatır), Claude Code ayar dosyasındaki plan türü ve hesap kimliği, hangi Claude uygulamalarının kurulu ve açık olduğu. Parolaları, giriş anahtarlarını ve sohbetleri okumaz.

**Sakladıkları:** Kullanıcı klasöründeki `ClaudeProfiles` klasöründe profil adları, ayarlar, son kullanım değerleri, plan, hesap kimliğinin kısa bir bölümü ve PIN koyduysan geri çevrilemeyen özeti. Eklediğin profillerin Claude verileri de aynı klasördedir.

## Bilmen gerekenler

- **PIN basit bir kilittir, gerçek güvenlik değildir.** Bir iş arkadaşının profilini yanlışlıkla ya da merakla açmasını önler. Aynı Windows hesabını kullanan biri dosyalara yine ulaşabilir. Gizli verilerle çalışıyorsan ayrı Windows hesapları kullan.
- Claude'un bunun için resmi bir arayüzü yok. Claude güncellenince kota gösterimi ya da adlar bozulabilir.
- Silinen profilin klasörü Geri Dönüşüm Kutusu'na taşınır. Uygulama kaldırılınca profillerin kalır.

## Sorumluluk

Uygulamayı kullanmanın sorumluluğu kullanana aittir.

- Yalnızca kendi Claude hesabını kullan, başkasına kullandırma. Uygulama hangi profilde kota kaldığını gösterir, bu başkasının hesabını kullanma izni değildir.
- [Anthropic'in koşullarına](https://www.anthropic.com/legal/consumer-terms) ve iş yerinin kurallarına uy. İş bilgisayarına kurmadan önce izin al.
- PIN'in o bilgisayardaki veriler için yeterli olup olmadığına ortak bilgisayarı kuran kişi karar verir.
- Uygulama hiçbir garanti vermeden sunulur. Yasaların izin verdiği ölçüde Kodpen ve katkıda bulunanlar veri kaybından, hesap kısıtlamalarından ya da başka zararlardan sorumlu değildir. Ayrıntı [lisansta](LICENSE).

## Lisans

[MIT](LICENSE)
