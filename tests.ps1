# Проверки логики Kapsula без запуска интерфейса: калькулятор, единицы, таймер, напоминания,
# преобразования текста, чтение QR-кода и распознавание текста.
# Запуск:  powershell -ExecutionPolicy Bypass -File tests.ps1
# -Exe путь — проверить другую сборку (например, собранную build.ps1 -Out, пока Kapsula.exe занят); по умолчанию Kapsula.exe рядом
param([string]$Exe)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
Add-Type -AssemblyName System.Drawing
if (-not $Exe) { $Exe = Join-Path $here 'Kapsula.exe' }
$asm = [Reflection.Assembly]::LoadFile((Resolve-Path $Exe).Path)
$script:pass = 0; $script:fail = 0

function T($name, $got, $want) {
    if ("$got" -eq "$want") { $script:pass++ }
    else { $script:fail++; "FAIL  $name`n      получено: [$got]`n      ожидалось: [$want]" }
}

# Вызов статического метода с out-параметрами: возвращает массив аргументов после вызова и результат
function Call($type, $method, [object[]]$a) {
    $m = $asm.GetType("Kapsula.$type").GetMethod($method)
    $arr = New-Object object[] $a.Length
    for ($i = 0; $i -lt $a.Length; $i++) { $arr[$i] = if ($a[$i] -is [psobject] -and $a[$i].PSObject.BaseObject) { $a[$i].PSObject.BaseObject } else { $a[$i] } }
    $r = $m.Invoke($null, $arr)
    return @{ Result = $r; Args = $arr }
}

# --- калькулятор
foreach ($c in @(@('2400 * 15%', '360'), @('5/2', '2,5'), @('(2+3)*4', '20'), @('10 - 3 - 2', '5'), @('1,5 + 1,5', '3'))) {
    $r = Call 'Calc' 'TryCalc' @($c[0], $null)
    T "calc $($c[0])" $r.Args[1] $c[1]
}
foreach ($bad in 'привет', '42', 'notepad', '2 +') {
    $r = Call 'Calc' 'TryCalc' @($bad, $null)
    T "calc отклоняет '$bad'" $r.Result $false
}

# --- единицы
$r = Call 'Calc' 'TryConvert' @('5 миль в км', $null);  T 'мили в км' $r.Args[1] '5 миль = 8,047 км'
$r = Call 'Calc' 'TryConvert' @('2 кг в фунт', $null);  T 'кг в фунты' $r.Args[1] '2 кг = 4,409 фунт'
$r = Call 'Calc' 'TryConvert' @('5 кг в км', $null);    T 'разные величины отклоняются' $r.Result $false

# --- таймер
$r = Call 'Calc' 'TryTimer' @('таймер 10 мин', [TimeSpan]::Zero); T 'таймер 10 мин' $r.Args[1].TotalMinutes 10
$r = Call 'Calc' 'TryTimer' @('90 сек', [TimeSpan]::Zero);       T '90 сек' $r.Args[1].TotalSeconds 90
$r = Call 'Calc' 'TryTimer' @('2 часа', [TimeSpan]::Zero);       T '2 часа' $r.Args[1].TotalHours 2
$r = Call 'Calc' 'TryTimer' @('десять минут', [TimeSpan]::Zero); T 'слова без цифр отклоняются' $r.Result $false

# --- секундомер (Chrono.cs): счёт вверх, «Стоп» как пауза, круги, сброс; текст, команда и что показывает карточка
$chrT = $asm.GetType('Kapsula.Chrono')
$chr = [Activator]::CreateInstance($chrT)
$c0 = [datetime]'2026-12-15 10:00:00'
function ChrDo($m, $sec) { [void]$chrT.GetMethod($m).Invoke($chr, @($c0.AddSeconds($sec))) }
function ChrAt($sec) { (Call 'Chrono' 'Text' @($chrT.GetMethod('Elapsed').Invoke($chr, @($c0.AddSeconds($sec))))).Result }
function ChrIs($p) { $chrT.GetProperty($p).GetValue($chr, $null) }
T 'секундомер: новый — на нуле и стоит' "$(ChrIs 'Zero') $(ChrIs 'Running')" 'True False'
ChrDo 'Lap' 5
T 'секундомер: круг, пока стоит, не отмечается' $chrT.GetProperty('Laps').GetValue($chr, $null).Count 0
ChrDo 'Start' 0
T 'секундомер: «Старт» — идёт' (ChrIs 'Running') $true
T 'секундомер: через 41,9 с — 0:41 (секунды вниз)' (ChrAt 41.9) '0:41'
ChrDo 'Lap' 41; ChrDo 'Lap' 83
ChrDo 'Start' 85
T 'секундомер: второй «Старт» на ходу счёт не сбивает' (ChrAt 90) '1:30'
ChrDo 'Stop' 90
T 'секундомер: «Стоп» — стоит, не на нуле' "$(ChrIs 'Running') $(ChrIs 'Zero')" 'False False'
T 'секундомер: на паузе время не идёт' (ChrAt 200) '1:30'
ChrDo 'Start' 300
T 'секундомер: «Старт» после паузы продолжает с того же места' (ChrAt 310) '1:40'
ChrDo 'Lap' 310
$chrLaps = $chrT.GetProperty('Laps').GetValue($chr, $null)
$chrLapLines = $chrT.GetMethod('LapLines')   # список — прямо в Invoke: Call развернул бы его в object[]
T 'секундомер: круги — последний сверху, длина — от прошлой отметки' (($chrLapLines.Invoke($null, @($chrLaps, 2))) -join ' | ') 'Круг 3 — 0:17 | Круг 2 — 0:42'
T 'секундомер: все круги' (($chrLapLines.Invoke($null, @($chrLaps, 30))) -join ' | ') 'Круг 3 — 0:17 | Круг 2 — 0:42 | Круг 1 — 0:41'
ChrDo 'Stop' 320
[void]$chrT.GetMethod('Reset').Invoke($chr, @())
T 'секундомер: «Сброс» — на нуле, кругов нет' "$(ChrIs 'Zero') $($chrT.GetProperty('Laps').GetValue($chr, $null).Count) $(ChrAt 400)" 'True 0 0:00'
ChrDo 'Start' 0
for ($i = 1; $i -le 120; $i++) { ChrDo 'Lap' $i }
T 'секундомер: кругов не больше 99' $chrT.GetProperty('Laps').GetValue($chr, $null).Count 99
T 'секундомер: часы ушли назад — не меньше набежавшего' ((Call 'Chrono' 'Total' @($c0, [TimeSpan]::FromSeconds(5), $c0.AddHours(-1))).Result.TotalSeconds) 5
T 'секундомер: стоит — только набежавшее' ((Call 'Chrono' 'Total' @([datetime]::MinValue, [TimeSpan]::FromSeconds(7), $c0)).Result.TotalSeconds) 7
foreach ($c in @(@(0, '0:00'), @(-3, '0:00'), @(59.99, '0:59'), @(600, '10:00'), @(3599, '59:59'), @(3600, '1:00:00'), @(3725, '1:02:05'), @(36000, '10:00:00'))) {
    T "секундомер: $($c[0]) с — «$($c[1])»" ((Call 'Chrono' 'Text' @([TimeSpan]::FromSeconds($c[0]))).Result) $c[1]
}
foreach ($c in @(@('секундомер', $true), @('Секундомер', $true), @('секу', $true), @('секундомер круг', $true), @('stopwatch', $true),
                 @('сек', $false), @('секунды', $false), @('90 сек', $false), @('секунда', $false), @('stop', $false))) {
    T "секундомер: команда «$($c[0])» — $(if ($c[1]) { 'он' } else { 'не он' })" ((Call 'Chrono' 'Word' @([string]$c[0])).Result) $c[1]
}
# карточка таймера на «Заметке» открывается на том, что идёт: (таймер, секундомер идёт, сейчас на секундомере) → на секундомере
foreach ($c in @(@($true, $false, $true, $false), @($false, $true, $false, $true), @($true, $true, $true, $true), @($true, $true, $false, $false), @($false, $false, $true, $true), @($false, $false, $false, $false))) {
    T "секундомер: карточка — таймер $($c[0]), секундомер $($c[1]), была на секундомере $($c[2])" ((Call 'Chrono' 'CardShows' @([bool]$c[0], [bool]$c[1], [bool]$c[2])).Result) $c[3]
}

# --- напоминания
$now = Get-Date '2026-11-11 17:50:00'
$cases = @(
    @('через 10 мин чай', '11.11 18:00', 'Чай', $false),
    @('в 18:30 созвон', '11.11 18:30', 'Созвон', $false),
    @('завтра в 9 позвонить маме', '12.11 09:00', 'Позвонить маме', $false),
    @('каждый день в 23:00 таблетки', '11.11 23:00', 'Таблетки', $true),
    @('напомни через 2 часа выключить духовку', '11.11 19:50', 'Выключить духовку', $false),
    @('в 9 зарядка', '12.11 09:00', 'Зарядка', $false)
)
foreach ($c in $cases) {
    $r = Call 'Calc' 'TryReminder' @($c[0], $now, [datetime]::MinValue, '', $false)
    T "напоминание '$($c[0])' время" $r.Args[2].ToString('dd.MM HH:mm') $c[1]
    T "напоминание '$($c[0])' текст" $r.Args[3] $c[2]
    T "напоминание '$($c[0])' повтор" $r.Args[4] $c[3]
}
foreach ($bad in 'просто текст без времени', 'в 25:00 ошибка') {
    $r = Call 'Calc' 'TryReminder' @($bad, $now, [datetime]::MinValue, '', $false)
    T "напоминание отклоняет '$bad'" $r.Result $false
}

# --- преобразования текста
T 'раскладка en->ru' (Call 'TextTools' 'FixLayout' @('ghbdtn')).Result 'привет'
T 'раскладка ru->en' (Call 'TextTools' 'FixLayout' @('руддщ')).Result 'hello'
T 'транслит' (Call 'TextTools' 'Translit' @('Привет, мир')).Result 'Privet, mir'
T 'заголовок' (Call 'TextTools' 'Title' @('привет большой мир')).Result 'Привет Большой Мир'
T 'base64 туда-обратно' (Call 'TextTools' 'B64Dec' @((Call 'TextTools' 'B64Enc' @('Kapsula — тест')).Result)).Result 'Kapsula — тест'

# --- QR-код: сетка тестового кода лежит рядом в tests-qr.txt
$hex = (Get-Content (Join-Path $here 'tests-qr.txt') -Raw).Trim()
$n = 160
function QrBitmap($scale, $bg, $angle) {
    $bmp = New-Object System.Drawing.Bitmap 1600, 1000, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.Clear($bg)
    $qr = New-Object System.Drawing.Bitmap ($n * $scale), ($n * $scale)
    $gq = [System.Drawing.Graphics]::FromImage($qr); $gq.Clear([System.Drawing.Color]::White)
    for ($y = 0; $y -lt $n; $y++) { for ($x = 0; $x -lt $n; $x++) {
        $v = [Convert]::ToInt32($hex.Substring($y * 40 + [int][math]::Floor($x / 4), 1), 16)
        if ((($v -shr (3 - ($x % 4))) -band 1) -eq 1) { $gq.FillRectangle([System.Drawing.Brushes]::Black, $x * $scale, $y * $scale, $scale, $scale) }
    } }
    $gq.Dispose()
    if ($angle -ne 0) { $g.TranslateTransform(800, 500); $g.RotateTransform($angle); $g.DrawImage($qr, [single](-$qr.Width / 2), [single](-$qr.Height / 2)); $g.ResetTransform() }
    else { $g.DrawImage($qr, 500, 200) }
    $g.Dispose(); $qr.Dispose()
    return ,$bmp
}
$light = [System.Drawing.Color]::FromArgb(245, 245, 245); $dark = [System.Drawing.Color]::FromArgb(32, 33, 36)
foreach ($c in @(@(3, $light, 0, 'крупный'), @(1, $light, 0, 'мелкий'), @(2, $dark, 0, 'тёмный фон'), @(3, $light, 90, 'поворот 90'), @(3, $light, 7, 'наклон 7'))) {
    $bmp = QrBitmap $c[0] $c[1] $c[2]
    T "QR $($c[3])" (Call 'Qr' 'Decode' @($bmp)).Result 'https://example.com/kapsula-qr-test'
    $bmp.Dispose()
}
$empty = New-Object System.Drawing.Bitmap 800, 600, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
T 'QR на пустой картинке не находится' ([string](Call 'Qr' 'Decode' @($empty)).Result) ''

# --- распознавание текста (встроенный движок Windows)
$img = New-Object System.Drawing.Bitmap 900, 220, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($img); $g.Clear([System.Drawing.Color]::White)
$g.TextRenderingHint = 'AntiAlias'
$f = New-Object System.Drawing.Font 'Segoe UI', 26
$g.DrawString('Счёт на оплату № 48213', $f, [System.Drawing.Brushes]::Black, 30, 30)
$g.DrawString('Invoice total: 184500', $f, [System.Drawing.Brushes]::Black, 30, 110)
$g.Dispose()
$ms = New-Object IO.MemoryStream; $img.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
$ocrArgs = New-Object object[] 1
$ocrArgs[0] = [byte[]]$ms.ToArray()
$text = $asm.GetType('Kapsula.Ocr').GetMethod('Recognize').Invoke($null, $ocrArgs)
$flat = ($text -replace '\s+', ' ')
T 'OCR: русская строка' ($flat -match '48213') $true
# Кириллицу Windows читает, только если стоит русский пакет распознавания — на сервере сборки GitHub его нет.
# Без пакета Kapsula честно берёт английское распознавание (Ocr.Recognize), и слово по-русски не прочитать
$ruOcr = $false
try { $ruOcr = [Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType = WindowsRuntime]::IsLanguageSupported([Windows.Globalization.Language, Windows.Foundation, ContentType = WindowsRuntime]::new('ru')) } catch { }
if ($ruOcr) { T 'OCR: слово «оплату»' ($flat -match 'оплату') $true }
else { Write-Host '      OCR: слово «оплату» — пропущено, в Windows нет русского распознавания' }
T 'OCR: английская строка' ($flat -match 'Invoice total') $true

# --- автообновление: разбор версий и выбор релиза из ответа GitHub
foreach ($c in @(@('v0.2.1', '0.2.1.0'), @('0.3', '0.3.0.0'), @('v1.4.0-alpha', '1.4.0.0'))) {
    $r = Call 'Updater' 'TryParseVersion' @($c[0], $null)
    T "версия $($c[0])" $r.Args[1] $c[1]
}
foreach ($bad in 'latest', 'v1', '1.2.3.4', 'v1.x') {
    $r = Call 'Updater' 'TryParseVersion' @($bad, $null)
    T "версия отклоняет '$bad'" $r.Result $false
}
$h = 'a' * 64
$json = '[{"tag_name":"v0.2.0","draft":false,"assets":[{"name":"Kapsula.exe","browser_download_url":"https://x/020","digest":"sha256:' + $h + '"}]},' +
        '{"tag_name":"v0.9.0","draft":true,"assets":[{"name":"Kapsula.exe","browser_download_url":"https://x/090","digest":"sha256:' + $h + '"}]},' +
        '{"tag_name":"v0.5.0","draft":false,"assets":[{"name":"notes.txt","browser_download_url":"https://x/notes"}]},' +
        '{"tag_name":"v0.3.1-alpha","draft":false,"prerelease":true,"assets":[{"name":"Kapsula.exe.sha256","browser_download_url":"https://x/031sha"},{"name":"Kapsula.exe","browser_download_url":"https://x/031"}]}]'
$r = Call 'Updater' 'PickRelease' @($json, $null, $null, $null, $null)
T 'релиз: берётся самый новый с файлом, черновики пропускаются' $r.Args[1] '0.3.1.0'
T 'релиз: адрес файла' $r.Args[2] 'https://x/031'
T 'релиз: адрес контрольной суммы' $r.Args[4] 'https://x/031sha'
$one = '{"tag_name":"v0.2.0","assets":[{"name":"Kapsula.exe","browser_download_url":"https://x/020","digest":"sha256:' + $h + '"}]}'
$r = Call 'Updater' 'PickRelease' @($one, $null, $null, $null, $null)
T 'релиз: контрольная сумма из digest' $r.Args[3] $h
$r = Call 'Updater' 'PickRelease' @('[]', $null, $null, $null, $null)
T 'релиз: пустой список' $r.Result $false
# почему проверка не удалась — по-русски: английский текст исключений .NET остаётся только в error.log
$ft = $asm.GetType('Kapsula.Updater').GetMethod('FailText', [Reflection.BindingFlags]'NonPublic,Static')
function UpdFail($e) { $a = New-Object object[] 1; $a[0] = $e.PSObject.BaseObject; return $ft.Invoke($null, $a) }
T 'обновление: нет сети — по-русски' (UpdFail (New-Object System.Net.WebException("The remote name could not be resolved: 'api.github.com'"))) 'нет связи с GitHub'
T 'обновление: файл программы занят — по-русски' (UpdFail (New-Object System.IO.IOException('The process cannot access the file'))) 'не получилось заменить файл программы'
T 'обновление: свой отказ проверки — как есть' (UpdFail (New-Object System.Exception('контрольная сумма не совпала, обновление отброшено'))) 'контрольная сумма не совпала, обновление отброшено'
T 'обновление: непонятный ответ — без английского' (UpdFail (New-Object System.ArgumentException('Invalid JSON primitive: x'))) 'непонятный ответ GitHub'
# откуда можно качать файл обновления (Updater.AllowedUrl): только релизы своего репозитория по https. Адрес сверяется таким,
# каким его запросит загрузка: «..» и «\» Uri разбирает, и по началу строки чужой репозиторий проходил
$auM = $asm.GetType('Kapsula.Updater').GetMethod('AllowedUrl', [Reflection.BindingFlags]'NonPublic,Static')
T 'обновление: проверка адресов — без --updatefeed' ($null -eq $asm.GetType('Kapsula.Updater').GetField('FeedOverride').GetValue($null)) $true
function AU($u) { $a = New-Object object[] 1; $a[0] = $u; return $auM.Invoke($null, $a) }
$auRel = 'https://github.com/cxxperman/kapsula.txt/releases/download/'
foreach ($c in @(
    @("${auRel}v0.9.8/Kapsula.exe", $true, 'свой релиз'),
    @("${auRel}v0.9.8/Kapsula.exe.sha256", $true, 'контрольная сумма своего релиза'),
    @('https://github.com/someone/kapsula.txt/releases/download/v0.9.8/Kapsula.exe', $false, 'чужой репозиторий'),
    @('https://github.com/cxxperman/kapsula.txt.evil/releases/download/v1/Kapsula.exe', $false, 'репозиторий с тем же началом имени'),
    @('https://github.com/cxxperman/kapsula.txt/archive/v1.zip', $false, 'не файл релиза'),
    @('http://github.com/cxxperman/kapsula.txt/releases/download/v0.9.8/Kapsula.exe', $false, 'http вместо https'),
    @("${auRel}../../../evil/kapsula.txt/releases/download/v1/Kapsula.exe", $false, '«..» уводят в чужой репозиторий'),
    @("${auRel}v1/../../../../evil/repo/releases/download/v1/Kapsula.exe", $false, '«..» после тега уводят в чужой репозиторий'),
    @("${auRel}..\..\..\evil\x\Kapsula.exe", $false, '«..\» с обратной косой чертой'),
    @("${auRel}%2e%2e/%2E%2E/%2e%2e/evil/x/Kapsula.exe", $false, '«%2e%2e» — «..» в кодировке адреса'),
    @('https://github.com.evil.example/cxxperman/kapsula.txt/releases/download/v1/Kapsula.exe', $false, 'чужой сайт с github.com в начале имени'),
    @('https://github.com@evil.example/cxxperman/kapsula.txt/releases/download/v1/Kapsula.exe', $false, 'чужой сайт за «@»'),
    @("https://evil.example/$auRel", $false, 'свой адрес внутри чужого'),
    @('не адрес', $false, 'не адрес'),
    @('', $false, 'пустой адрес'))) {
    T "обновление: адрес файла — $($c[2])" (AU $c[0]) $c[1]
}
T 'обновление: адреса нет — нельзя' (AU $null) $false

# «Что нового» после обновления: один раз на версию — по последней увиденной (Updater.NewsDue), а не по ключу --updated:
# обновление мог поставить core.txt. Первый запуск на компьютере — не обновление
function ND($seen, $cur, $fresh) { (Call 'Updater' 'NewsDue' @([string]$seen, [string]$cur, [bool]$fresh)).Result }
T 'что нового: версия новее увиденной — показать' (ND '0.9.7' '0.9.8' 0) $true
T 'что нового: ту же версию уже видели' (ND '0.9.8' '0.9.8' 0) $false
T 'что нового: вернулись на старую версию — не показывать' (ND '0.9.9' '0.9.8' 0) $false
T 'что нового: первый запуск на компьютере — не обновление' (ND '' '0.9.8' 1) $false
T 'что нового: увиденной нет, а настройки есть — обновились со старой версии' (ND '' '0.9.8' 0) $true
T 'что нового: версии сравниваются числами — 0.10.0 новее 0.9.10' (ND '0.9.10' '0.10.0' 0) $true
T 'что нового: 0.9.9 не новее 0.9.10' (ND '0.9.10' '0.9.9' 0) $false
$newsTextM = $asm.GetType('Kapsula.Updater').GetMethod('NewsText')   # массив — прямо в Invoke: Call развернул бы его в object[]
T 'что нового: пункты — по строке' ($newsTextM.Invoke($null, @(,[string[]]@('а', 'б')))) "• а`n• б"
T 'что нового: без пунктов — пусто' ($newsTextM.Invoke($null, @($null))) ''
T 'что нового: у версии без пунктов — просто «обновлена до»' ($null -eq (Call 'Updater' 'News' @('0.0.1')).Result) $true
# встроенный список: у каждой версии два-три коротких пункта — в карточке три строки, строка — до 46 знаков
$newsList = $asm.GetType('Kapsula.Updater').GetField('NewsList', [Reflection.BindingFlags]'NonPublic,Static').GetValue($null)
T 'что нового: список не пуст' ($newsList.Length -gt 0) $true
T 'что нового: для проверки (--newstest) — самые свежие пункты' ($asm.GetType('Kapsula.Updater').GetProperty('LatestNews').GetValue($null)) $newsList[0][0]
foreach ($nv in $newsList) {
    $nPts = @($nv | Select-Object -Skip 1)
    T "что нового $($nv[0]): номер версии читается" (Call 'Updater' 'TryParseVersion' @($nv[0], $null)).Result $true
    T "что нового $($nv[0]): два-три пункта" ($nPts.Count -ge 2 -and $nPts.Count -le 3) $true
    T "что нового $($nv[0]): пункты не длиннее 46 знаков" (@($nPts | Where-Object { $_.Length -gt 46 }) -join ' | ') ''
    T "что нового $($nv[0]): пункты находятся по версии" ((Call 'Updater' 'News' @($nv[0])).Result -join '|') ($nPts -join '|')
}
# порядок выпуска (README, «Выпуск новой версии»): номер в version.txt подняли — допишите пункты этой версии в
# Updater.NewsList. Иначе у неё будет только «обновлена до», а пункты, записанные под другой номер, не покажутся ни разу
$curVer = $asm.GetType('Kapsula.Updater').GetProperty('CurrentText').GetValue($null)
$newsAhead = @($newsList | Where-Object { -not (ND $_[0] $curVer 0) })
T "что нового: у версии $curVer есть пункты в Updater.NewsList (или в списке версия новее)" ($newsAhead.Count -gt 0) $true

# --- Discord: разбор уведомления от плагина XSOverlay (Vencord)
$notif = '{"type":1,"timeout":3,"title":"Аня (#общий, Сервер)","content":"привет <color=#7289da>@Макс</color>, идём?","useBase64Icon":false,"icon":"default","sourceApp":"Vencord"}'
$envl = '{"sender":"Vencord","target":"xsoverlay","command":"SendNotification","jsonData":' + (ConvertTo-Json $notif) + ',"rawData":null}'
$r = Call 'DiscordBridge' 'Parse' @($envl, $null, $null, $null)
T 'Discord: уведомление разобрано' $r.Result $true
T 'Discord: заголовок' $r.Args[1] 'Аня (#общий, Сервер)'
T 'Discord: теги цвета убраны' $r.Args[2] 'привет @Макс, идём?'
$r = Call 'DiscordBridge' 'Parse' @('{"command":"Other","jsonData":"{}"}', $null, $null, $null)
T 'Discord: чужая команда отклонена' $r.Result $false
$r = Call 'DiscordBridge' 'Parse' @('не json', $null, $null, $null)
T 'Discord: мусор отклонён' $r.Result $false
T 'Discord: плагин XSOverlay включён' (Call 'DiscordBridge' 'XsOverlayOn' @('{"plugins":{"Other":{"enabled":false},"XSOverlay":{"enabled":true,"webSocketPort":42070}}}')).Result $true
T 'Discord: плагин XSOverlay выключен' (Call 'DiscordBridge' 'XsOverlayOn' @('{"plugins":{"XSOverlay":{"enabled":false},"Other":{"enabled":true}}}')).Result $false
T 'Discord: источник discord.com разрешён' (Call 'DiscordBridge' 'OriginAllowed' @('https://discord.com')).Result $true
T 'Discord: источник canary разрешён' (Call 'DiscordBridge' 'OriginAllowed' @('https://canary.discord.com')).Result $true
T 'Discord: посторонний сайт запрещён' (Call 'DiscordBridge' 'OriginAllowed' @('https://evil.example')).Result $false
T 'Discord: подделка под discord.com запрещена' (Call 'DiscordBridge' 'OriginAllowed' @('https://discord.com.evil.example')).Result $false

# --- погода: какая часть светового дня прошла
$noon = Get-Date '2026-06-01 12:00:00'
T 'Погода: полдень между 06:00 и 18:00 — половина дня' (Call 'IslandWindow' 'DayProgress' @('06:00', '18:00', $noon)).Result 0.5
T 'Погода: ночью солнца нет' (Call 'IslandWindow' 'DayProgress' @('06:00', '18:00', (Get-Date '2026-06-01 23:00:00'))).Result -1
T 'Погода: непонятное время не ломает расчёт' (Call 'IslandWindow' 'DayProgress' @('', 'abc', $noon)).Result -1

# --- поиск файлов и названия плееров
T 'Поиск файлов: опасные символы убраны' (Call 'FileSearch' 'Sanitize' @("a' OR 1=1 --")).Result 'a OR 1=1 --'
T 'Поиск файлов: шаблоны убраны' (Call 'FileSearch' 'Sanitize' @('100%_[x]')).Result '100x'
T 'Поиск файлов: слишком короткий запрос не ищется' (Call 'FileSearch' 'Find' @('ab', 6)).Result.Count 0
T 'Плеер: имя из exe' (Call 'MediaWatcher' 'PrettyName' @('Spotify.exe')).Result 'Spotify'
T 'Плеер: имя из пути' (Call 'MediaWatcher' 'PrettyName' @('C:\Program Files\AIMP\AIMP.exe')).Result 'AIMP'
T 'Плеер: имя программы из магазина' (Call 'MediaWatcher' 'PrettyName' @('SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify')).Result 'SpotifyMusic'
T 'Плеер: Firefox по хешу папки установки' (Call 'MediaWatcher' 'PrettyName' @('308046B0AF4A39CB')).Result 'Firefox'
T 'Плеер: 16 обычных букв — не Firefox' (Call 'MediaWatcher' 'PrettyName' @('ABCDEFGHIJKLMNOP')).Result 'ABCDEFGHIJKLMNOP'
# обложка: первые 10 секунд трека — каждую секунду, до минуты — раз в 3 секунды, без обложки — до двух минут, потом не читается;
# картинка, оставшаяся от прошлого трека того же альбома, сверяется и дальше — раз в 15 секунд
function CW($age, $tries, $has, $carried = $false) { (Call 'MediaWatcher' 'CoverWanted' @([int]$age, [int]$tries, [bool]$has, [bool]$carried)).Result }
T 'Плеер: обложка в первые 10 секунд — каждую секунду' ("" + (CW 3000 3 $true) + ';' + (CW 9000 4 $true)) 'True;True'
T 'Плеер: обложка до минуты — раз в 3 секунды' ("" + (CW 30000 30 $true) + ';' + (CW 31000 31 $true)) 'True;False'
T 'Плеер: обложка после минуты не перечитывается' ("" + (CW 61000 60 $true) + ';' + (CW 3600000 3600 $true)) 'False;False'
T 'Плеер: обложки нет — ищем до двух минут' ("" + (CW 90000 90 $false) + ';' + (CW 121000 120 $false)) 'True;False'
T 'Плеер: картинка прошлого трека того же альбома — после минуты раз в 15 секунд' ("" + (CW 75000 75 $true $true) + ';' + (CW 78000 78 $true $true) + ';' + (CW 3600000 3600 $true $true)) 'True;False;True'
T 'Плеер: картинка прошлого трека в первую минуту — как обычно' ("" + (CW 30000 30 $true $true) + ';' + (CW 31000 31 $true $true)) 'True;False'

T 'Громкость плеера: процесс подходит к названию' (Call 'AppVolume' 'Matches' @('Spotify', 'SpotifyMusic')).Result $true
T 'Громкость плеера: чужой процесс не подходит' (Call 'AppVolume' 'Matches' @('chrome', 'Spotify')).Result $false
T 'Громкость плеера: слишком короткое имя не подходит' (Call 'AppVolume' 'Matches' @('ab', 'abc')).Result $false

# --- микшер на «Главной»: звук дочерних процессов — к программе (AppVolume.JoinsParent, GroupPid), имя и значок громкости
T 'микшер: вкладка браузера — к браузеру' (Call 'AppVolume' 'JoinsParent' @('chrome', 'chrome')).Result $true
T 'микшер: имя процесса без учёта регистра' (Call 'AppVolume' 'JoinsParent' @('Discord', 'discord')).Result $true
T 'микшер: WebView2 — к программе, которая его открыла' (Call 'AppVolume' 'JoinsParent' @('msedgewebview2', 'Cider')).Result $true
T 'микшер: WebView2 оболочки Windows — сам по себе' (Call 'AppVolume' 'JoinsParent' @('msedgewebview2', 'explorer')).Result $false
T 'микшер: игру из Steam к Steam не относим' (Call 'AppVolume' 'JoinsParent' @('cs2', 'steam')).Result $false
T 'микшер: встроенный браузер Steam — к Steam' (Call 'AppVolume' 'JoinsParent' @('steamwebhelper', 'steam')).Result $true
T 'микшер: Steam к своему браузеру не относим' (Call 'AppVolume' 'JoinsParent' @('steam', 'steamwebhelper')).Result $false
T 'микшер: пустое имя — сам по себе' (Call 'AppVolume' 'JoinsParent' @('', '')).Result $false
$mxKv = 'System.Collections.Generic.KeyValuePair[uint32,string]'
$mxProcs = New-Object "System.Collections.Generic.Dictionary[uint32,$mxKv]"
foreach ($mxP in @(@(10, 1, 'explorer'), @(20, 10, 'Cider'), @(21, 20, 'msedgewebview2'), @(22, 21, 'msedgewebview2'), @(30, 10, 'firefox'), @(31, 30, 'firefox'),
        @(40, 10, 'steam'), @(41, 40, 'cs2'), @(50, 10, 'msedgewebview2'), @(60, 999, 'Discord'), @(70, 71, 'loop'), @(71, 70, 'loop'))) {
    $mxProcs[[uint32]$mxP[0]] = New-Object $mxKv ([uint32]$mxP[1]), $mxP[2]
}
function MxGroup($pid0) { (Call 'AppVolume' 'GroupPid' @([uint32]$pid0, $mxProcs)).Result }   # не GP: это сокращение Get-ItemProperty
T 'микшер: звук WebView2 у Cider — строка Cider' (MxGroup 22) 20
T 'микшер: звуковой процесс Firefox — строка Firefox' (MxGroup 31) 30
T 'микшер: главный процесс — сам себе строка' (MxGroup 30) 30
T 'микшер: игра — своя строка, не Steam' (MxGroup 41) 41
T 'микшер: WebView2 оболочки — своя строка' (MxGroup 50) 50
T 'микшер: родителя уже нет — своя строка' (MxGroup 60) 60
T 'микшер: незнакомый процесс — как есть' (MxGroup 12345) 12345
T 'микшер: замкнутая цепочка родителей не зависает' ((MxGroup 70) -in @(70, 71)) $true
T 'микшер: имя — описание из exe' (Call 'IslandWindow' 'MixerName' @('Google Chrome', 'chrome')).Result 'Google Chrome'
T 'микшер: пустое описание — имя файла' (Call 'IslandWindow' 'MixerName' @('  ', 'cs2')).Result 'cs2'
T 'микшер: длинное описание — имя файла' (Call 'IslandWindow' 'MixerName' @(('x' * 40), 'game')).Result 'game'
T 'микшер: описания нет — имя файла' (Call 'IslandWindow' 'MixerName' @($null, 'Spotify')).Result 'Spotify'
function VG($v, $m) { '{0:X}' -f (Call 'IslandWindow' 'VolGlyph' @([double]$v, [bool]$m)).Result }
T 'громкость: значок без звука' (VG 0.9 $true) 'E74F'
T 'громкость: значок на нуле' (VG 0 $false) 'E74F'
T 'громкость: значок тихо, средне, громко' ((VG 0.2 $false) + ';' + (VG 0.5 $false) + ';' + (VG 0.8 $false)) 'E993;E994;E995'

# --- Steam через Millennium: откуда разрешено качать значок и кто может подключаться
T 'Steam: значок с сервера Steam разрешён' (Call 'SteamBridge' 'IconAllowed' @('https://avatars.steamstatic.com/abc_medium.jpg')).Result $true
T 'Steam: значок с чужого сайта запрещён' (Call 'SteamBridge' 'IconAllowed' @('https://example.com/a.jpg')).Result $false
T 'Steam: значок по http запрещён' (Call 'SteamBridge' 'IconAllowed' @('http://avatars.steamstatic.com/a.jpg')).Result $false
T 'Steam: подключение из клиента Steam разрешено' (Call 'SteamBridge' 'OriginAllowed' @('https://steamloopback.host')).Result $true
T 'Steam: подключение с сайта запрещено' (Call 'SteamBridge' 'OriginAllowed' @('https://evil.example')).Result $false
T 'Steam: вид уведомления по-русски' (Call 'SteamBridge' 'KindName' @('Friend Online')).Result 'Друг в сети'

T 'Steam: ссылка входа в лобби разрешена' (Call 'SteamBridge' 'InviteUrlAllowed' @('steam://joinlobby/570/109775241000000000/76561197960265735')).Result $true
T 'Steam: запуск с подключением разрешён' (Call 'SteamBridge' 'InviteUrlAllowed' @('steam://rungame/730/76561197960265735/+connect%201.2.3.4')).Result $true
T 'Steam: обычная ссылка — не приглашение' (Call 'SteamBridge' 'InviteUrlAllowed' @('steam://open/friends')).Result $false
T 'Steam: чужой адрес запрещён' (Call 'SteamBridge' 'SteamUrlAllowed' @('https://example.com/x')).Result $false
T 'Steam: адрес с пробелами и кавычками запрещён' (Call 'SteamBridge' 'SteamUrlAllowed' @('steam://run/1" & calc.exe')).Result $false
T 'Steam: плагин лежит внутри exe' ($asm.GetType('Kapsula.SteamBridge').GetProperty('BundledVersion').GetValue($null, $null) -match '^\d+\.\d+\.\d+$') $true
T 'Steam: версия из plugin.json' (Call 'SteamBridge' 'VersionOf' @('{ "name": "kapsula", "version": "1.2.3" }')).Result '1.2.3'

# --- Steam: разбор файлов библиотеки
$vdf = "`"libraryfolders`"`n{`n`t`"0`"`n`t{`n`t`t`"path`"`t`t`"C:\\Program Files (x86)\\Steam`"`n`t}`n`t`"1`"`n`t{`n`t`t`"path`"`t`t`"D:\\SteamLibrary`"`n`t}`n}"
$libs = (Call 'Steam' 'LibraryPaths' @($vdf)).Result
T 'Steam: две библиотеки' $libs.Count 2
T 'Steam: путь второй библиотеки' $libs[1] 'D:\SteamLibrary'
$acf = "`"AppState`"`n{`n`t`"appid`"`t`t`"1145360`"`n`t`"name`"`t`t`"Hades`"`n`t`"StateFlags`"`t`t`"4`"`n`t`"BytesToDownload`"`t`t`"100`"`n`t`"BytesDownloaded`"`t`t`"100`"`n}"
$g = (Call 'Steam' 'ParseManifest' @($acf)).Result
T 'Steam: название игры' $g.Name 'Hades'
T 'Steam: игра готова' $g.Ready $true
$g2 = (Call 'Steam' 'ParseManifest' @($acf.Replace('"4"', '"1026"'))).Result
T 'Steam: игра в загрузке не готова' $g2.Ready $false
$svc = (Call 'Steam' 'ParseManifest' @($acf.Replace('Hades', 'Steamworks Common Redistributables'))).Result
T 'Steam: служебный пакет пропущен' ($svc -eq $null) $true
# библиотека программ: какие пакеты Steam — не игры, папка установки, «установлена» с ожидающим обновлением
foreach ($c in @(@('228980', 'Steamworks Common Redistributables', $true), @('1493710', 'Proton Experimental', $true), @('1887720', 'Proton 8.0', $true), @('1628350', 'Steam Linux Runtime 3.0 (sniper)', $true),
    @('1', 'Steamworks SDK Redist', $true), @('2', 'Some Game Redistributable', $true), @('250820', 'SteamVR', $false), @('570', 'Dota 2', $false), @('3', 'Protonic Battle', $true), @('4', 'Hades', $false))) {
    T "Steam: «$($c[1])» — служебный: $($c[2])" ((Call 'Steam' 'IsTool' @($c[0], $c[1])).Result) $c[2]
}
$acfDir = "`"AppState`"`n{`n`t`"appid`"`t`t`"570`"`n`t`"name`"`t`t`"Dota 2`"`n`t`"StateFlags`"`t`t`"6`"`n`t`"installdir`"`t`t`"dota 2 beta`"`n}"
$gd = (Call 'Steam' 'ParseManifest' @($acfDir)).Result
T 'Steam: папка установки из appmanifest' $gd.InstallDir 'dota 2 beta'
T 'Steam: ждёт обновления (6) — установлена, но не «готова»' ("" + $gd.Installed + ';' + $gd.Ready) 'True;False'
T 'Steam: в загрузке (1026) — не установлена' ((Call 'Steam' 'ParseManifest' @($acf.Replace('"4"', '"1026"'))).Result.Installed) $false
T 'Steam: Proton из appmanifest пропущен' ($null -eq (Call 'Steam' 'ParseManifest' @($acfDir.Replace('Dota 2', 'Proton 9.0'))).Result) $true
$vdf3 = "`"libraryfolders`"`n{`n`t`"0`"`n`t{`n`t`t`"path`"`t`t`"C:\\Program Files (x86)\\Steam`"`n`t`t`"apps`"`n`t`t{`n`t`t`t`"570`"`t`t`"1`"`n`t`t}`n`t}`n`t`"1`"`n`t{`n`t`t`"path`"`t`t`"E:\\Games\\Steam`"`n`t}`n`t`"2`"`n`t{`n`t`t`"path`"`t`t`"E:\\Games\\Steam`"`n`t}`n}"
T 'Steam: библиотеки без повторов' (((Call 'Steam' 'LibraryPaths' @($vdf3)).Result) -join ';') 'C:\Program Files (x86)\Steam;E:\Games\Steam'
T 'Steam: адрес запуска' (Call 'Steam' 'RunUri' @('570')).Result 'steam://rungameid/570'
# манифесты читаются заново, только когда поменялись время изменения или размер файла (Steam.Manifest) — на временной папке
$tmpSt = Join-Path ([IO.Path]::GetTempPath()) ('kapsula-steam-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $tmpSt | Out-Null
$acfF = Join-Path $tmpSt 'appmanifest_570.acf'
[IO.File]::WriteAllText($acfF, $acfDir)
$acfT = [DateTime]::new(2026, 1, 2, 3, 4, 5, [DateTimeKind]::Utc); $acfL = (Get-Item $acfF).Length
$mg = (Call 'Steam' 'Manifest' @($acfF, $acfT, [long]$acfL)).Result
T 'Steam: манифест с диска — игра и папка установки рядом с ним' ($mg.Name + '|' + $mg.Dir) ('Dota 2|' + (Join-Path $tmpSt 'common\dota 2 beta'))
$mg.Name = 'Испорчено снаружи'
[IO.File]::WriteAllText($acfF, $acfDir.Replace('Dota 2', 'Dota 3'))
T 'Steam: тот же манифест (время и размер прежние) — из памяти, копией' ((Call 'Steam' 'Manifest' @($acfF, $acfT, [long]$acfL)).Result.Name) 'Dota 2'
T 'Steam: манифест поменялся — читается заново' ((Call 'Steam' 'Manifest' @($acfF, $acfT.AddSeconds(1), [long]$acfL)).Result.Name) 'Dota 3'
[IO.File]::WriteAllText($acfF, $acfDir.Replace('Dota 2', 'Proton 9.0'))
T 'Steam: служебный пакет из манифеста — null' ($null -eq (Call 'Steam' 'Manifest' @($acfF, $acfT.AddSeconds(2), [long]$acfL)).Result) $true
Remove-Item -Recurse -Force $tmpSt
# Epic Games: разбор файла .item на строке
$epic = '{ "FormatVersion": 0, "bIsIncompleteInstall": false, "LaunchExecutable": "FortniteGame/Binaries/Win64/FortniteLauncher.exe", "DisplayName": "Фортнайт", "InstallLocation": "D:/Epic/Fortnite", "CatalogNamespace": "fn", "CatalogItemId": "4fe75bbc5a674f4f9b356b5c90567da5", "AppName": "Fortnite", "bIsExecutable": true, "AppCategories": ["public", "games", "applications"] }'
$eg = (Call 'Epic' 'ParseItem' @($epic)).Result
T 'Epic: название' $eg.Name 'Фортнайт'
T 'Epic: exe игры' $eg.Exe 'D:\Epic\Fortnite\FortniteGame\Binaries\Win64\FortniteLauncher.exe'
T 'Epic: адрес запуска' $eg.Uri 'com.epicgames.launcher://apps/fn%3A4fe75bbc5a674f4f9b356b5c90567da5%3AFortnite?action=launch&silent=true'
T 'Epic: дополнение пропущено' ($null -eq (Call 'Epic' 'ParseItem' @($epic.Replace('"public", "games"', '"addons"'))).Result) $true
T 'Epic: служебный пакет (hidden) пропущен' ($null -eq (Call 'Epic' 'ParseItem' @($epic.Replace('"public", "games"', '"hidden"'))).Result) $true
T 'Epic: незаконченная установка пропущена' ($null -eq (Call 'Epic' 'ParseItem' @($epic.Replace('"bIsIncompleteInstall": false', '"bIsIncompleteInstall": true'))).Result) $true
T 'Epic: без exe пропущено' ($null -eq (Call 'Epic' 'ParseItem' @($epic.Replace('FortniteGame/Binaries/Win64/FortniteLauncher.exe', ''))).Result) $true
T 'Epic: битый JSON — пропуск' ($null -eq (Call 'Epic' 'ParseItem' @('{ не json')).Result) $true

# --- спектр звука: чистый тон должен дать пик ровно в своей частотной ячейке
$fre = New-Object double[] 1024; $fim = New-Object double[] 1024
for ($i = 0; $i -lt 1024; $i++) { $fre[$i] = [Math]::Sin(2 * [Math]::PI * 37 * $i / 1024) }
$fft = $asm.GetType('Kapsula.Spectrum').GetMethod('Fft')
$fa = New-Object object[] 2; $fa[0] = [double[]]$fre; $fa[1] = [double[]]$fim
[void]$fft.Invoke($null, $fa)
$best = 0; $bestV = 0
for ($i = 1; $i -lt 512; $i++) { $v = [Math]::Sqrt($fre[$i] * $fre[$i] + $fim[$i] * $fim[$i]); if ($v -gt $bestV) { $bestV = $v; $best = $i } }
T 'спектр: пик тона' $best 37
T 'спектр: высота пика' ([Math]::Round($bestV)) 512

# --- быстрая заметка из строки ввода
$iw = $asm.GetType('Kapsula.IslandWindow')
$nc = $iw.GetMethod('NoteCommandText')
T 'заметка: текст после слова' $nc.Invoke($null, @('заметка купить молоко')) 'купить молоко'
T 'заметка: «запиши»' $nc.Invoke($null, @('Запиши позвонить в 5')) 'позвонить в 5'
T 'заметка: обычный запрос' $nc.Invoke($null, @('notepad')) ''
T 'заметка: одно слово без текста' $nc.Invoke($null, @('заметка ')) ''

# --- Gemini: тело запроса и разбор потока ответа
Add-Type -AssemblyName System.Web.Extensions
$gc = $asm.GetType('Kapsula.GeminiChat'); $cm = $asm.GetType('Kapsula.ChatMsg')
function Msg($role, $text) { $m = [Activator]::CreateInstance($cm); $cm.GetField('Role').SetValue($m, $role); $cm.GetField('Text').SetValue($m, $text); return $m }
$hist = [Activator]::CreateInstance(([System.Collections.Generic.List`1]).MakeGenericType($cm)); $hist.Add((Msg 'user' 'привет')); $hist.Add((Msg 'assistant' 'здравствуйте')); $hist.Add((Msg 'user' 'как дела?'))
$ga = New-Object object[] 3; $ga[0] = 'gemini-3.8-flash'; $ga[1] = $hist; $ga[2] = $null
$gbody = $gc.GetMethod('Body').Invoke($null, $ga)
$gjson = (New-Object System.Web.Script.Serialization.JavaScriptSerializer).Serialize($gbody) | ConvertFrom-Json
T 'gemini: модель' $gjson.model 'gemini-3.8-flash'
T 'gemini: разговор не сохраняется' $gjson.store $false
T 'gemini: шаги по ролям' (($gjson.input | ForEach-Object { $_.type }) -join ',') 'user_input,model_output,user_input'
T 'gemini: текст шага' $gjson.input[2].content[0].text 'как дела?'
$pa = New-Object object[] 2; $pa[0] = 'data: {"delta":{"type":"text","text":"Привет"},"event_type":"step.delta","index":0}'; $pa[1] = $null
T 'gemini: кусок текста из потока' $gc.GetMethod('Piece').Invoke($null, $pa) 'Привет'
$pa[0] = 'data: {"event_type":"step.start","index":0,"step":{"type":"model_output"}}'; $pa[1] = $null
T 'gemini: служебное событие без текста' ($null -eq $gc.GetMethod('Piece').Invoke($null, $pa)) $true
$pa[0] = 'data: {"error":{"code":"not_found","message":"нет такой модели"},"event_type":"error"}'; $pa[1] = $null
[void]$gc.GetMethod('Piece').Invoke($null, $pa)
T 'gemini: ошибка из потока' $pa[1] 'нет такой модели'
$pa[0] = '{"error":{"message":"gemini-3.8-flash is currently experiencing high demand","code":"service_unavailable"}}'; $pa[1] = $null
[void]$gc.GetMethod('Piece').Invoke($null, $pa)
T 'gemini: ошибка перегрузки отдельной строкой' $pa[1] 'gemini-3.8-flash is currently experiencing high demand'

# --- наушники: разбор сигнала о заряде
$ebT = $asm.GetType('Kapsula.Earbuds'); $parse = $ebT.GetMethod('Parse')
function Buds([string]$hex) { $b = [byte[]]($hex.Split(' ') | ForEach-Object { [Convert]::ToByte($_, 16) }); $a = New-Object object[] 2; $a[0] = $b; $a[1] = -50; return $parse.Invoke($null, $a) }
function BF($o, $n) { $o.GetType().GetField($n).GetValue($o) }
$pro = Buds '07 19 01 0E 20 2B 97 8F 01 00 00'
T 'наушники: модель' (BF $pro 'Model') 'AirPods Pro'
T 'наушники: левый' (BF $pro 'Left') 70
T 'наушники: правый' (BF $pro 'Right') 90
T 'наушники: футляр неизвестен' (BF $pro 'Case') -1
T 'наушники: самый низкий заряд' $pro.GetType().GetProperty('Lowest').GetValue($pro) 70
$max = Buds '07 19 01 0A 20 02 F8 80 00 00 00'
T 'наушники: Max — модель' (BF $max 'Model') 'AirPods Max'
T 'наушники: Max — одна батарея' (BF $max 'Single') 80
T 'наушники: Max — подпись' $max.GetType().GetProperty('Text').GetValue($max) '80%'
$usbc = Buds '07 19 01 1F 20 2B 00 80 05 12 C5 0D'
T 'наушники: Max USB-C — точный процент из соседнего байта' (BF $usbc 'Single') 5
$usbc2 = Buds '07 19 01 1F 20 2B 07 80 4A 12 C5 0D'
T 'наушники: Max USB-C — 74%' (BF $usbc2 'Single') 74
$usbc3 = Buds '07 19 01 1F 20 2B 07 80 05 12 C5 0D'
T 'наушники: Max USB-C — байт не сходится с десятками, берём десятки' (BF $usbc3 'Single') 70
T 'наушники: чужой сигнал Apple' ($null -eq (Buds '10 05 01 18 44 00 00 00 00')) $true
T 'наушники: неизвестная модель' ($null -eq (Buds '07 19 01 FF FF 00 99 00 00')) $true
# Beats: у Studio Buds два наушника и футляр, у накладных Solo 3 и Studio 3 — одна батарея
$sb = Buds '07 19 01 11 20 2B 97 86 01 00 00'
T 'наушники: Studio Buds — не одна батарея' (BF $sb 'Single') -1
T 'наушники: Studio Buds — левый' (BF $sb 'Left') 70
T 'наушники: Studio Buds — правый' (BF $sb 'Right') 90
T 'наушники: Studio Buds — футляр' (BF $sb 'Case') 60
T 'наушники: Solo 3 — одна батарея' (BF (Buds '07 19 01 06 20 02 F8 80 00 00 00') 'Single') 80
T 'наушники: Studio 3 — одна батарея' (BF (Buds '07 19 01 09 20 02 F8 80 00 00 00') 'Single') 80

# --- Bluetooth: мышь, клавиатура, геймпад (BtBattery.Kind, GroupName; IslandWindow.LowMark, GadgetGlyph)
function BK($cls, $name) { (Call 'BtBattery' 'Kind' @([uint32]$cls, $name)).Result }
T 'Bluetooth: DualSense по классу — геймпад' (BK 0x2508 'DualSense Wireless Controller') 'gamepad'
T 'Bluetooth: класс клавиатуры' (BK 0x2540 'K') 'keyboard'
T 'Bluetooth: класс мыши' (BK 0x2580 'M') 'mouse'
T 'Bluetooth: клавиатура с тачпадом — клавиатура' (BK 0x25C0 'combo') 'keyboard'
T 'Bluetooth: класс телефона' (BK 0x5A020C 'Pixel 9') 'phone'
T 'Bluetooth: наушники — не геймпад и не мышь' (BK 0x240418 'AirPods Max') ''
T 'Bluetooth: класс известен — имя не перебивает' (BK 0x240418 'Controller Audio') ''
T 'Bluetooth LE: геймпад Xbox по имени' (BK 0 'Xbox Wireless Controller') 'gamepad'
T 'Bluetooth LE: мышь по имени' (BK 0 'MX Master 3S') 'mouse'
T 'Bluetooth LE: клавиатура по имени' (BK 0 'Keyboard K380') 'keyboard'
T 'Bluetooth LE: незнакомое устройство' (BK 0 'Surface Pen') ''
function BG($n) { (Call 'BtBattery' 'GroupName' @($n)).Result }
T 'Bluetooth: узел громкой связи — то же устройство' (BG 'AirPods Max Hands-Free AG') 'AirPods Max'
T 'Bluetooth: служба звука Apple «- Find My» — те же наушники' (BG 'AirPods Max (Анна) - Find My') 'AirPods Max (Анна)'
T 'Bluetooth: узел LE с подчёркиванием — то же устройство' (BG 'LE_WH-1000XM4') 'WH-1000XM4'
T 'Bluetooth: узел LE с дефисом — то же устройство' (BG 'LE-Bose QC35 II') 'Bose QC35 II'
T 'Bluetooth: пометка LE в конце — то же устройство' (BG 'Galaxy Buds2 Pro (A1B2) LE') 'Galaxy Buds2 Pro (A1B2)'
T 'Bluetooth: обычное имя не меняется' (BG 'MX Master 3S') 'MX Master 3S'
T 'Bluetooth: имя «LE» не съедается' (BG 'LE') 'LE'
# склейка узлов (BtBattery.Merge): классические узлы — первыми, как в BtBattery.Connected. Итог — «подключено заряд звук»
$btT = $asm.GetType('Kapsula.BtBattery'); $btDevT = $asm.GetType('Kapsula.BtBattery+Device')
function BtMap { , $btT.GetMethod('Groups').Invoke($null, @()) }   # тот же словарь, что в BtBattery.Connected (имена без учёта регистра)
function BtNode($map, $name, $le, $con, $bat, $aud, $cls) { [void]$btT.GetMethod('Merge').Invoke($null, @($map, [string]$name, [bool]$le, [bool]$con, [int]$bat, [bool]$aud, [uint32]$cls)) }
function BtSum($map, $key) { if (-not $map.ContainsKey($key)) { 'нет' } else { $d = $map[$key]; "$($btDevT.GetField('Connected').GetValue($d)) $($btDevT.GetField('Battery').GetValue($d)) $($btDevT.GetField('Audio').GetValue($d))" } }
$bm = BtMap; BtNode $bm 'WH-1000XM4' $false $false -1 $false 0x240404; BtNode $bm 'WH-1000XM4 Hands-Free AG' $false $false -1 $true 0; BtNode $bm 'LE_WH-1000XM4' $true $true 70 $false 0
T 'Bluetooth: наушники играют с телефона, узел LE «подключён» — не подключены' (BtSum $bm 'WH-1000XM4') 'False -1 True'
$bm = BtMap; BtNode $bm 'Bose QC35 II' $false $false -1 $false 0x240418; BtNode $bm 'LE-Bose QC35 II' $true $true 50 $false 0
T 'Bluetooth: наушники с классом «звук», узел службы назван иначе — узел LE не подключает' (BtSum $bm 'Bose QC35 II') 'False -1 False'
$bm = BtMap; BtNode $bm 'Bose QC35 II' $false $false -1 $false 0x240418; BtNode $bm 'LE-BOSE QC35 II' $true $true 50 $false 0
T 'Bluetooth: узел LE назван заглавными — то же устройство, а не второе' $bm.Count 1
T 'Bluetooth: узел LE назван заглавными — наушники не подключает' (BtSum $bm 'Bose QC35 II') 'False -1 False'
$bm = BtMap; BtNode $bm 'WH-1000XM4 Stereo' $false $true 80 $true 0; BtNode $bm 'LE_WH-1000XM4' $true $true 60 $false 0
T 'Bluetooth: наушники подключены — заряд классического узла, а не LE' (BtSum $bm 'WH-1000XM4') 'True 80 True'
$bm = BtMap; BtNode $bm 'WH-1000XM4 Stereo' $false $true -1 $true 0; BtNode $bm 'LE_WH-1000XM4' $true $true 60 $false 0
T 'Bluetooth: классический узел заряда не знает — заряд от LE' (BtSum $bm 'WH-1000XM4') 'True 60 True'
$bm = BtMap; BtNode $bm 'MX Master 3S' $true $true 45 $false 0
T 'Bluetooth LE: мышь без классических узлов' (BtSum $bm 'MX Master 3S') 'True 45 False'
$bm = BtMap; BtNode $bm 'Xbox Wireless Controller' $false $false 90 $false 0x2508; BtNode $bm 'Xbox Wireless Controller' $true $true 40 $false 0
T 'Bluetooth LE: геймпад, когда-то подключённый по классическому Bluetooth, — подключён, заряд свежий' (BtSum $bm 'Xbox Wireless Controller') 'True 40 False'
$bm = BtMap; BtNode $bm 'MX Master 3S' $true $false 45 $false 0
T 'Bluetooth LE: отключённое устройство не в счёт' (BtSum $bm 'MX Master 3S') 'нет'
function LM($p, $w) { (Call 'IslandWindow' 'LowMark' @([int]$p, [int]$w)).Result }
T 'заряд: 60% — молчим' (LM 60 101) 101
T 'заряд: 18% — пора сказать о 20%' (LM 18 101) 20
T 'заряд: 18% после надписи о 20% — молчим' (LM 18 20) 20
T 'заряд: 9% после 20% — пора сказать о 10%' (LM 9 20) 10
T 'заряд: сразу 5% — одна надпись, о 10%' (LM 5 101) 10
T 'заряд: 23% после надписи — ещё не сброс' (LM 23 20) 20
T 'заряд: зарядили выше 25% — снова можно предупреждать' (LM 30 10) 101
T 'заряд: неизвестен — ничего не меняем' (LM -1 20) 20
T 'Bluetooth: значок геймпада' ('{0:X}' -f (Call 'IslandWindow' 'GadgetGlyph' @('gamepad')).Result) 'E7FC'
T 'Bluetooth: значок мыши и клавиатуры' (('{0:X}' -f (Call 'IslandWindow' 'GadgetGlyph' @('mouse')).Result) + ';' + ('{0:X}' -f (Call 'IslandWindow' 'GadgetGlyph' @('keyboard')).Result)) 'E962;E765'
T 'Bluetooth: незнакомое устройство — знак Bluetooth' ('{0:X}' -f (Call 'IslandWindow' 'GadgetGlyph' @('')).Result) 'E702'

# --- календарь: подписи времени
$cal = $asm.GetType('Kapsula.Calendar'); $ce = $asm.GetType('Kapsula.CalEvent')
$nowT = [DateTime]::new(2026, 3, 10, 14, 0, 0)
function Ev($start, $allDay) { $e = [Activator]::CreateInstance($ce); $ce.GetField('Start').SetValue($e, $start); $ce.GetField('AllDay').SetValue($e, $allDay); $ce.GetField('Subject').SetValue($e, 'x'); return $e }
T 'календарь: сегодня' $cal.GetMethod('When').Invoke($null, @((Ev $nowT.AddHours(1) $false), $nowT)) 'сегодня в 15:00'
T 'календарь: завтра' $cal.GetMethod('When').Invoke($null, @((Ev $nowT.AddDays(1).AddMinutes(-270) $false), $nowT)) 'завтра в 9:30'
T 'календарь: весь день' $cal.GetMethod('When').Invoke($null, @((Ev $nowT.Date $true), $nowT)) 'сегодня, весь день'
T 'календарь: через минуты' $cal.GetMethod('In').Invoke($null, @($nowT.AddMinutes(10), $nowT)) 'через 10 мин'
T 'календарь: через часы' $cal.GetMethod('In').Invoke($null, @($nowT.AddMinutes(65), $nowT)) 'через 1 ч 5 мин'
T 'календарь: уже началось' $cal.GetMethod('In').Invoke($null, @($nowT.AddMinutes(-1), $nowT)) 'сейчас'
# событие без места (день рождения в проверке KAPSULA_DEMOLONG) — место пустое, а не null: неделя и день не падают
T 'календарь: место по умолчанию — пустое' ($null -ne $ce.GetField('Location').GetValue([Activator]::CreateInstance($ce))) $true

# --- календарь: дата события по-русски, даже если в Windows английский формат
$ceT = $asm.GetType('Kapsula.CalEvent'); $ce = [Activator]::CreateInstance($ceT); $ceT.GetField('Subject').SetValue($ce, 'Врач'); $ceT.GetField('Location').SetValue($ce, ''); $ceT.GetField('Start').SetValue($ce, [datetime]'2026-12-15 09:30')
$was = [Threading.Thread]::CurrentThread.CurrentCulture; [Threading.Thread]::CurrentThread.CurrentCulture = 'en-US'; $cw = $asm.GetType('Kapsula.Calendar').GetMethod('When').Invoke($null, @($ce, [datetime]'2026-11-14 12:00')); [Threading.Thread]::CurrentThread.CurrentCulture = $was
T 'календарь: дата события по-русски и в английской Windows' $cw '15 декабря в 9:30'

# --- календарь по ссылке (Calendar.cs): разбор файла iCal, пояса, повторы, слияние с календарём Windows, ссылка и строка в настройках.
# Время событий переводится в пояс UTC+3 без летнего времени — проверки не зависят от пояса этого компьютера
$icT = $asm.GetType('Kapsula.Calendar'); $icE = $asm.GetType('Kapsula.CalEvent')
$icMsk = [TimeZoneInfo]::FindSystemTimeZoneById('Russian Standard Time')
$icInv = [Globalization.CultureInfo]::InvariantCulture
function IcsEv([string[]]$l) { "BEGIN:VEVENT`r`n" + ($l -join "`r`n") + "`r`nEND:VEVENT`r`n" }
function Ics([string[]]$evs) { "BEGIN:VCALENDAR`r`nVERSION:2.0`r`nPRODID:-//test//RU`r`n" + ($evs -join '') + "END:VCALENDAR`r`n" }
function IcsParse($text, $from, $to) { , $icT.GetMethod('ParseIcs').Invoke($null, @([string]$text, [datetime]$from, [datetime]$to, $icMsk)) }   # запятая — список целиком, а не по одному
function IcsShow($list) {
    @($list | ForEach-Object { $icE.GetField('Start').GetValue($_).ToString('dd.MM HH:mm', $icInv) + '–' + $icE.GetField('End').GetValue($_).ToString('dd.MM HH:mm', $icInv) + $(if ($icE.GetField('AllDay').GetValue($_)) { ' весь день' } else { '' }) + ' ' + $icE.GetField('Subject').GetValue($_) }) -join ' | '
}
$icBase = Ics @(
    (IcsEv @('DTSTART;VALUE=DATE:20261128', 'DTEND;VALUE=DATE:20261203', 'SUMMARY:Отпуск')),
    (IcsEv @('DTSTART:20261101T100000Z', 'DTEND:20261101T110000Z', 'SUMMARY:Давно прошло')),
    (IcsEv @('DTSTART:20261215T070000Z', 'DTEND:20261215T080000Z', 'SUMMARY:Созвон')),
    (IcsEv @('DTSTART;TZID=America/New_York:20261215T090000', 'DTEND;TZID=America/New_York:20261215T093000', 'SUMMARY:Врач')),
    (IcsEv @('DTSTART;TZID="W. Europe Standard Time":20261216T120000', 'DTEND;TZID="W. Europe Standard Time":20261216T130000', 'SUMMARY:Обед\, потом\nзвонок')),
    (IcsEv @('DTSTART:20261217T183000', 'DTEND:20261217T190000', "SUMMARY:Очень длин`r`n ное название")),
    (IcsEv @('DTSTART;TZID=Mars/Olympus:20261218T090000', 'DTEND;TZID=Mars/Olympus:20261218T100000')),
    (IcsEv @('DTSTART;VALUE=DATE:20261220', 'DTEND;VALUE=DATE:20261221', 'SUMMARY:День рождения', 'BEGIN:VALARM', 'ACTION:EMAIL', 'SUMMARY:Напоминание', 'TRIGGER:-PT15M', 'END:VALARM')))
T 'iCal: UTC, пояса IANA и Windows, без пояса, незнакомый пояс, весь день, перенос строки, \, и \n, напоминание внутри события' (IcsShow (IcsParse $icBase '2026-12-01' '2027-01-01')) ('28.11 00:00–03.12 00:00 весь день Отпуск | 15.12 10:00–15.12 11:00 Созвон | 15.12 17:00–15.12 17:30 Врач | 16.12 14:00–16.12 15:00 Обед, потом звонок | ' +
    '17.12 18:30–17.12 19:00 Очень длинное название | 18.12 09:00–18.12 10:00 Без названия | 20.12 00:00–21.12 00:00 весь день День рождения')
T 'iCal: строки с переводом LF тоже читаются' (IcsShow (IcsParse ((Ics @(IcsEv @('DTSTART:20261215T070000Z', 'SUMMARY:Созвон'))).Replace("`r`n", "`n")) '2026-12-01' '2027-01-01')) '15.12 10:00–15.12 10:00 Созвон'
T 'iCal: не календарь — событий нет' (IcsShow (IcsParse 'просто текст' '2026-12-01' '2027-01-01')) ''
T 'iCal: каждый день, 3 раза' (IcsShow (IcsParse (Ics @(IcsEv @('DTSTART:20261210T080000Z', 'DTEND:20261210T081500Z', 'RRULE:FREQ=DAILY;COUNT=3', 'SUMMARY:Зарядка'))) '2026-12-01' '2027-01-01')) '10.12 11:00–10.12 11:15 Зарядка | 11.12 11:00–11.12 11:15 Зарядка | 12.12 11:00–12.12 11:15 Зарядка'
T 'iCal: по будням (каждый день, только пн–пт), 5 раз — через выходные' (IcsShow (IcsParse (Ics @(IcsEv @('DTSTART;TZID=Europe/Moscow:20261211T093000', 'DTEND;TZID=Europe/Moscow:20261211T094500', 'RRULE:FREQ=DAILY;BYDAY=MO,TU,WE,TH,FR;COUNT=5', 'SUMMARY:Стендап'))) '2026-12-01' '2027-01-01')) ('11.12 09:30–11.12 09:45 Стендап | 14.12 09:30–14.12 09:45 Стендап | 15.12 09:30–15.12 09:45 Стендап | ' +
    '16.12 09:30–16.12 09:45 Стендап | 17.12 09:30–17.12 09:45 Стендап')
T 'iCal: каждую неделю по пн и ср до 16.12 включительно' (IcsShow (IcsParse (Ics @(IcsEv @('DTSTART;TZID=Europe/Moscow:20261207T100000', 'DTEND;TZID=Europe/Moscow:20261207T103000', 'RRULE:FREQ=WEEKLY;BYDAY=MO,WE;UNTIL=20261216T235959Z', 'SUMMARY:Планёрка'))) '2026-12-01' '2027-01-01')) ('07.12 10:00–07.12 10:30 Планёрка | 09.12 10:00–09.12 10:30 Планёрка | 14.12 10:00–14.12 10:30 Планёрка | 16.12 10:00–16.12 10:30 Планёрка')
T 'iCal: раз в две недели с января 2025 — сразу к окну, без сдвига' (IcsShow (IcsParse (Ics @(IcsEv @('DTSTART;TZID=Europe/Moscow:20250106T090000', 'DTEND;TZID=Europe/Moscow:20250106T100000', 'RRULE:FREQ=WEEKLY;INTERVAL=2', 'SUMMARY:Ретро'))) '2026-12-01' '2027-01-01')) '07.12 09:00–07.12 10:00 Ретро | 21.12 09:00–21.12 10:00 Ретро'
T 'iCal: весь день каждую неделю до даты UNTIL включительно' (IcsShow (IcsParse (Ics @(IcsEv @('DTSTART;VALUE=DATE:20261201', 'DTEND;VALUE=DATE:20261202', 'RRULE:FREQ=WEEKLY;UNTIL=20261215', 'SUMMARY:Бассейн'))) '2026-12-01' '2027-01-01')) ('01.12 00:00–02.12 00:00 весь день Бассейн | 08.12 00:00–09.12 00:00 весь день Бассейн | 15.12 00:00–16.12 00:00 весь день Бассейн')
T 'iCal: повтор после перехода на зимнее время остаётся в 10:00 по Берлину' (IcsShow (IcsParse (Ics @(IcsEv @('DTSTART;TZID=Europe/Berlin:20261019T100000', 'DTEND;TZID=Europe/Berlin:20261019T110000', 'RRULE:FREQ=WEEKLY;COUNT=3', 'SUMMARY:Берлин'))) '2026-10-01' '2026-12-01')) ('19.10 11:00–19.10 12:00 Берлин | 26.10 12:00–26.10 13:00 Берлин | 02.11 12:00–02.11 13:00 Берлин')
T 'iCal: раз в месяц — пока только первое событие' (IcsShow (IcsParse (Ics @((IcsEv @('DTSTART:20261205T100000Z', 'RRULE:FREQ=MONTHLY;BYMONTHDAY=5', 'SUMMARY:Счета')), (IcsEv @('DTSTART:20261105T100000Z', 'RRULE:FREQ=MONTHLY', 'SUMMARY:Ноябрьское')))) '2026-12-01' '2027-01-01')) '05.12 13:00–05.12 13:00 Счета'
T 'iCal: «каждый первый понедельник» в неделе не понимаем — только первое событие' (IcsShow (IcsParse (Ics @(IcsEv @('DTSTART:20261207T100000Z', 'RRULE:FREQ=WEEKLY;BYDAY=1MO', 'SUMMARY:Странное'))) '2026-12-01' '2027-01-01')) '07.12 13:00–07.12 13:00 Странное'
# исключения из повторов (EXDATE), перенесённые и отменённые повторы (RECURRENCE-ID), отменённые события, испорченное событие
$icWeekly = @('UID:plan-1@test', 'DTSTART;TZID=Europe/Moscow:20261207T100000', 'DTEND;TZID=Europe/Moscow:20261207T103000', 'RRULE:FREQ=WEEKLY;COUNT=3', 'SUMMARY:Планёрка')
$icNo14 = '07.12 10:00–07.12 10:30 Планёрка | 21.12 10:00–21.12 10:30 Планёрка'
T 'iCal: EXDATE в поясе события — повтора нет, COUNT его считает' (IcsShow (IcsParse (Ics @(IcsEv ($icWeekly + 'EXDATE;TZID=Europe/Moscow:20261214T100000'))) '2026-12-01' '2027-01-01')) $icNo14
T 'iCal: EXDATE в UTC для события в своём поясе' (IcsShow (IcsParse (Ics @(IcsEv ($icWeekly + 'EXDATE:20261214T070000Z'))) '2026-12-01' '2027-01-01')) $icNo14
T 'iCal: несколько EXDATE через запятую' (IcsShow (IcsParse (Ics @(IcsEv @('DTSTART:20261210T080000Z', 'DTEND:20261210T081500Z', 'RRULE:FREQ=DAILY;COUNT=3', 'EXDATE:20261210T080000Z,20261212T080000Z', 'SUMMARY:Зарядка'))) '2026-12-01' '2027-01-01')) '11.12 11:00–11.12 11:15 Зарядка'
T 'iCal: EXDATE днём у события на весь день' (IcsShow (IcsParse (Ics @(IcsEv @('DTSTART;VALUE=DATE:20261201', 'DTEND;VALUE=DATE:20261202', 'RRULE:FREQ=WEEKLY;UNTIL=20261215', 'EXDATE;VALUE=DATE:20261208', 'SUMMARY:Бассейн'))) '2026-12-01' '2027-01-01')) ('01.12 00:00–02.12 00:00 весь день Бассейн | 15.12 00:00–16.12 00:00 весь день Бассейн')
$icMoved = IcsEv @('UID:plan-1@test', 'RECURRENCE-ID;TZID=Europe/Moscow:20261214T100000', 'DTSTART;TZID=Europe/Moscow:20261215T120000', 'DTEND;TZID=Europe/Moscow:20261215T123000', 'SUMMARY:Планёрка')
T 'iCal: перенесённый повтор — только на новом месте (замена в файле раньше самого события)' (IcsShow (IcsParse (Ics @($icMoved, (IcsEv $icWeekly))) '2026-12-01' '2027-01-01')) '07.12 10:00–07.12 10:30 Планёрка | 15.12 12:00–15.12 12:30 Планёрка | 21.12 10:00–21.12 10:30 Планёрка'
T 'iCal: RECURRENCE-ID в UTC тоже находит свой повтор' (IcsShow (IcsParse (Ics @((IcsEv $icWeekly), (IcsEv @('UID:plan-1@test', 'RECURRENCE-ID:20261214T070000Z', 'DTSTART:20261214T090000Z', 'SUMMARY:Планёрка позже')))) '2026-12-01' '2027-01-01')) '07.12 10:00–07.12 10:30 Планёрка | 14.12 12:00–14.12 12:00 Планёрка позже | 21.12 10:00–21.12 10:30 Планёрка'
T 'iCal: замена чужого события (другой UID) повтор не трогает' (IcsShow (IcsParse (Ics @((IcsEv $icWeekly), (IcsEv @('UID:other@test', 'RECURRENCE-ID;TZID=Europe/Moscow:20261214T100000', 'DTSTART;TZID=Europe/Moscow:20261216T100000', 'SUMMARY:Другое')))) '2026-12-08' '2026-12-17')) '14.12 10:00–14.12 10:30 Планёрка | 16.12 10:00–16.12 10:00 Другое'
T 'iCal: отменённый повтор — его нет совсем' (IcsShow (IcsParse (Ics @((IcsEv $icWeekly), (IcsEv @('UID:plan-1@test', 'RECURRENCE-ID;TZID=Europe/Moscow:20261214T100000', 'DTSTART;TZID=Europe/Moscow:20261214T100000', 'STATUS:CANCELLED', 'SUMMARY:Планёрка')))) '2026-12-01' '2027-01-01')) $icNo14
T 'iCal: отменённое событие не показываем' (IcsShow (IcsParse (Ics @((IcsEv @('DTSTART:20261215T070000Z', 'STATUS:CANCELLED', 'SUMMARY:Отменили')), (IcsEv @('DTSTART:20261216T070000Z', 'STATUS:CONFIRMED', 'SUMMARY:Состоится')))) '2026-12-01' '2027-01-01')) '16.12 10:00–16.12 10:00 Состоится'
T 'iCal: испорченное событие (огромный INTERVAL) не роняет календарь' (IcsShow (IcsParse (Ics @((IcsEv @('DTSTART:20261210T080000Z', 'RRULE:FREQ=DAILY;INTERVAL=2000000000', 'SUMMARY:Сломанное')), (IcsEv @('DTSTART:20261215T070000Z', 'DTEND:20261215T080000Z', 'SUMMARY:Созвон')))) '2026-12-01' '2027-01-01')) '10.12 11:00–10.12 11:00 Сломанное | 15.12 10:00–15.12 11:00 Созвон'
# календарь Windows и по ссылке — одним списком: одно и то же событие (тот же календарь подключён и к Windows) — один раз
$icA = IcsParse (Ics @(IcsEv @('DTSTART:20261215T070000Z', 'DTEND:20261215T080000Z', 'SUMMARY:Созвон'))) '2026-12-01' '2027-01-01'
$icB = IcsParse (Ics @((IcsEv @('DTSTART:20261214T070000Z', 'SUMMARY:Раньше')), (IcsEv @('DTSTART:20261215T070000Z', 'DTEND:20261215T080000Z', 'SUMMARY:Созвон')))) '2026-12-01' '2027-01-01'
T 'iCal: слияние — без повторов и по времени' (IcsShow ($icT.GetMethod('Merge').Invoke($null, @($icA, $icB)))) '14.12 10:00–14.12 10:00 Раньше | 15.12 10:00–15.12 11:00 Созвон'
# часовые пояса: имена Windows (Outlook) и IANA (Google); незнакомый — нет пояса
T 'iCal: пояс IANA → Windows' ($icT.GetMethod('Zone').Invoke($null, @('Europe/Moscow'))).Id 'Russian Standard Time'
T 'iCal: пояс по имени Windows' ($icT.GetMethod('Zone').Invoke($null, @('Russian Standard Time'))).Id 'Russian Standard Time'
T 'iCal: незнакомый пояс — нет' ($null -eq $icT.GetMethod('Zone').Invoke($null, @('Mars/Olympus'))) $true
# ссылка: webcal:// — это https://; не ссылка — null и мягкое предупреждение
$icUrl = $icT.GetMethod('FeedHttpUrl')
T 'iCal: webcal:// превращается в https://' ($icUrl.Invoke($null, @('  webcal://example.com/cal/basic.ics '))) 'https://example.com/cal/basic.ics'
T 'iCal: https-ссылка остаётся как есть' ($icUrl.Invoke($null, @('https://calendar.google.com/calendar/ical/a%40b.c/private-x/basic.ics'))) 'https://calendar.google.com/calendar/ical/a%40b.c/private-x/basic.ics'
T 'iCal: не ссылка — null' ((@('ftp://example.com/a.ics', 'просто текст', '') | ForEach-Object { $null -eq $icUrl.Invoke($null, @([string]$_)) }) -join ',') 'True,True,True'
T 'iCal: предупреждение, если вставили не ссылку' (($icT.GetMethod('UrlHint').Invoke($null, @('abc'))).Contains('не ссылка на календарь')) $true
T 'iCal: у ссылки предупреждения нет' ($icT.GetMethod('UrlHint').Invoke($null, @('webcal://example.com/a.ics'))) ''
# почему не скачалось и что пишет строка под ссылкой
$icWhy = $icT.GetMethod('FeedReason')
T 'iCal: по ссылке не календарь' ($icWhy.Invoke($null, @([IO.InvalidDataException]::new('по ссылке не календарь')))) 'по ссылке не календарь'
T 'iCal: сервер молчит' ($icWhy.Invoke($null, @([Net.WebException]::new('x', [Net.WebExceptionStatus]::Timeout)))) 'сервер не ответил'
T 'iCal: нет интернета' ($icWhy.Invoke($null, @([Net.WebException]::new('x', [Net.WebExceptionStatus]::NameResolutionFailure)))) 'нет связи с сервером'
T 'iCal: нет защищённого соединения' ($icWhy.Invoke($null, @([Net.WebException]::new('x', [Net.WebExceptionStatus]::TrustFailure)))) 'нет защищённого соединения с сервером'
T 'iCal: прочее' ($icWhy.Invoke($null, @([Exception]::new('x')))) 'ошибка при скачивании'
$icSt = $icT.GetMethod('FeedStatus'); $icNow = [datetime]'2026-12-15 15:00'
T 'iCal: ссылки нет — строки нет' ($icSt.Invoke($null, @($false, 0, [datetime]::MinValue, $null, $icNow))) ''
T 'iCal: ещё не скачан' ($icSt.Invoke($null, @($true, 0, [datetime]::MinValue, $null, $icNow))) 'Загружаю календарь…'
T 'iCal: не скачался ни разу' ($icSt.Invoke($null, @($true, 0, [datetime]::MinValue, 'сервер не ответил', $icNow))) 'Не удалось загрузить: сервер не ответил.'
T 'iCal: скачан сегодня' ($icSt.Invoke($null, @($true, 3, [datetime]'2026-12-15 14:05', $null, $icNow))) 'Обновлено в 14:05 · впереди событий: 3.'
T 'iCal: скачан вчера, сегодня не скачивается' ($icSt.Invoke($null, @($true, 0, [datetime]'2026-12-14 9:05', 'нет связи с сервером', $icNow))) 'Обновлено 14 декабря в 9:05 · впереди событий: 0. Обновить не удалось: нет связи с сервером.'
T 'iCal: причина в строке под ссылкой — без «не удалось» дважды' ($icSt.Invoke($null, @($true, 0, [datetime]::MinValue, ($icWhy.Invoke($null, @([Exception]::new('x')))), $icNow))) 'Не удалось загрузить: ошибка при скачивании.'

# --- проверка камеры из настроек (PhoneCam.cs): страница ищет «Kapsula Camera» и сообщает, что вышло, — подпись по-русски
$pcT = $asm.GetType('Kapsula.PhoneCam')
function PvT($m) { $pcT.GetMethod('PreviewText').Invoke($null, @([string]$m)) }
T 'камера: проверка включается' (PvT 'start') 'Включаю камеру…'
T 'камера: картинка есть — размер и что камера выключится' (PvT 'ok 1280x720') 'Так «Kapsula Camera» видят Discord, Zoom и браузеры · 1280×720. Камера выключится, когда вы закроете это окно.'
T 'камера: браузер не видит камеру' ((PvT 'nocam').Contains('не видит «Kapsula Camera»')) $true
T 'камера: Windows запретила камеры' ((PvT 'err NotAllowedError').Contains('«Конфиденциальность и защита» → «Камера»')) $true
T 'камера: камера занята' ((PvT 'err NotReadableError').StartsWith('Камера занята')) $true
T 'камера: незнакомая ошибка — без английского' (PvT 'err WeirdError') 'Камера не включилась. Закройте окно и откройте проверку снова.'
T 'камера: без браузера' ((PvT 'nobrowser').Contains('WebView2')) $true
$pvPage = $pcT.GetMethod('PreviewPage').Invoke($null, @())
T 'камера: страница открывает только «Kapsula Camera» и без микрофона' ($pvPage.Contains("indexOf('Kapsula')") -and $pvPage.Contains('audio:false') -and -not $pvPage.Contains('audio:true')) $true

# --- расход Claude Code: из строки журнала берутся только числа токенов; один ответ считается один раз, вчерашние не считаются
$cu = $asm.GetType('Kapsula.ClaudeUsage')
$cu.GetMethod('Reset').Invoke($null, @())
$today = [DateTime]::Now.Date
$stamp = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ss.fffZ')
$old = [DateTime]::UtcNow.AddDays(-3).ToString('yyyy-MM-ddTHH:mm:ss.fffZ')
function UsageLine($id, $ts) { '{"parentUuid":"x","message":{"model":"m","id":"' + $id + '","type":"message","role":"assistant","content":[],"usage":{"input_tokens":2,"cache_creation_input_tokens":300,"cache_read_input_tokens":4000,"output_tokens":150,"iterations":[{"input_tokens":2,"output_tokens":150}]}},"type":"assistant","uuid":"u","timestamp":"' + $ts + '"}' }
$cnt = $cu.GetMethod('Count')
T 'расход: новый ответ' $cnt.Invoke($null, @((UsageLine 'msg_a1' $stamp), $today)) $true
T 'расход: та же запись второй строкой' $cnt.Invoke($null, @((UsageLine 'msg_a1' $stamp), $today)) $false
T 'расход: вчерашний ответ' $cnt.Invoke($null, @((UsageLine 'msg_b2' $old), $today)) $false
$userLine = '{"type":"user","message":{"role":"user","content":"hi"},"timestamp":"' + $stamp + '"}'
T 'расход: строка пользователя' $cnt.Invoke($null, @($userLine, $today)) $false
[void]$cnt.Invoke($null, @((UsageLine 'msg_c3' $stamp), $today))
T 'расход: выход' $cu.GetField('Out').GetValue($null) 300
T 'расход: ввод' $cu.GetField('In').GetValue($null) 4
T 'расход: кэш' ("$($cu.GetField('CacheRead').GetValue($null))/$($cu.GetField('CacheWrite').GetValue($null))") '8000/600'
T 'расход: ответов' $cu.GetField('Replies').GetValue($null) 2
T 'расход: сокращение' $cu.GetMethod('Short').Invoke($null, @([long]1234567)) '1,2 млн'
T 'расход: за неделю вместе с прошлыми днями' $cu.GetProperty('Week').GetValue($null) 450
$cu.GetMethod('Reset').Invoke($null, @())

# --- сведения для сообщения об ошибке: имя пользователя Windows в них не попадает
$scrub = $iw.GetMethod('Scrub')
$sample = "в файле $env:USERPROFILE\AppData\Roaming\Kapsula\x.txt"
T 'ошибка: путь к профилю скрыт' $scrub.Invoke($null, @($sample)) 'в файле %USERPROFILE%\AppData\Roaming\Kapsula\x.txt'
if ($env:USERNAME.Length -ge 3) { T 'ошибка: имя пользователя скрыто' ($scrub.Invoke($null, @("C:\Users\$env:USERNAME\file")) -notmatch [regex]::Escape($env:USERNAME)) $true }

# --- Claude Code: наши хуки добавляются и убираются, чужие настройки и чужие хуки остаются как были
$cb = $asm.GetType('Kapsula.ClaudeBridge')
$tmpSet = Join-Path ([IO.Path]::GetTempPath()) "kapsula-test-settings-$PID.json"
$orig = '{"autoUpdatesChannel":"latest","hooks":{"Stop":[{"hooks":[{"type":"command","command":"echo hi"}]}]}}'
[IO.File]::WriteAllText($tmpSet, $orig)
$cb.GetField('SettingsOverride').SetValue($null, $tmpSet)
T 'claude: до подключения' $cb.GetProperty('Installed').GetValue($null) $false
T 'claude: подключение' $cb.GetMethod('Install').Invoke($null, @()) $null
$after = Get-Content $tmpSet -Raw | ConvertFrom-Json
T 'claude: подключено' $cb.GetProperty('Installed').GetValue($null) $true
T 'claude: чужая настройка цела' $after.autoUpdatesChannel 'latest'
T 'claude: чужой хук цел' $after.hooks.Stop[0].hooks[0].command 'echo hi'
T 'claude: наш хук разрешений' $after.hooks.PermissionRequest[0].hooks[0].url 'http://127.0.0.1:42072/claude/permission'
T 'claude: вид хука' $after.hooks.PermissionRequest[0].hooks[0].type 'http'
T 'claude: копия прежнего файла' ([IO.File]::ReadAllText("$tmpSet.kapsula-bak")) $orig
[void]$cb.GetMethod('Install').Invoke($null, @())
$twice = Get-Content $tmpSet -Raw | ConvertFrom-Json
T 'claude: повторное подключение не дублирует' @($twice.hooks.PermissionRequest).Count 1
T 'claude: отключение' $cb.GetMethod('Remove').Invoke($null, @()) $null
$gone = Get-Content $tmpSet -Raw | ConvertFrom-Json
T 'claude: после отключения' $cb.GetProperty('Installed').GetValue($null) $false
T 'claude: чужой хук остался' $gone.hooks.Stop[0].hooks[0].command 'echo hi'
T 'claude: наших событий нет' ($gone.hooks.PSObject.Properties.Name -join ',') 'Stop'
[IO.File]::WriteAllText($tmpSet, '{ это не json')
T 'claude: битый файл не трогаем' ([string]$cb.GetMethod('Install').Invoke($null, @()) -ne '') $true
T 'claude: битый файл цел' ([IO.File]::ReadAllText($tmpSet)) '{ это не json'
Remove-Item $tmpSet, "$tmpSet.kapsula-bak" -ErrorAction SilentlyContinue
$cb.GetField('SettingsOverride').SetValue($null, $null)

# --- «claude …» в Windows Terminal: обратная косая черта в конце не съедает закрывающую кавычку
$wq = $iw.GetMethod('WtQuoted', [Reflection.BindingFlags]'NonPublic,Static')
T 'claude: папка в кавычках' ($wq.Invoke($null, @('C:\proj'))) '"C:\proj"'
T 'claude: корень диска — косая черта удвоена' ($wq.Invoke($null, @('D:\'))) '"D:\\"'

# --- QR-код для телефона: наш кодировщик → наш же декодер, для ссылок разной длины (версии 1–6)
$qm = $asm.GetType('Kapsula.QrMake'); $qd = $asm.GetType('Kapsula.Qr')
foreach ($s in @('hi', 'http://192.168.1.23:42075/?k=0123456789abcdef01234567', 'https://example.com/' + ('x' * 90))) {
    $m = $qm.GetMethod('Encode').Invoke($null, @($s))
    $n = $m.GetLength(0); $sc = 6
    $bmp = [System.Drawing.Bitmap]::new(($n + 8) * $sc, ($n + 8) * $sc)
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.Clear([System.Drawing.Color]::White)
    for ($y = 0; $y -lt $n; $y++) { for ($x = 0; $x -lt $n; $x++) { if ($m[$y, $x]) { $g.FillRectangle([System.Drawing.Brushes]::Black, ($x + 4) * $sc, ($y + 4) * $sc, $sc, $sc) } } }
    $g.Dispose()
    T "qr: туда и обратно ($($s.Length) симв.)" ($qd.GetMethod('Decode').Invoke($null, [object[]]@($bmp.PSObject.BaseObject))) $s
    $bmp.Dispose()
}

# --- пульт с телефона: длинный текст в адресе читается целиком (больше одного пакета)
$rh = $asm.GetType('Kapsula.Phone').GetMethod('ReadHead', [Reflection.BindingFlags]'NonPublic,Static')
$longReq = "GET /do?k=x&a=type&v=" + [Uri]::EscapeDataString('привет ' * 285) + " HTTP/1.1`r`nHost: a`r`n`r`n"
$longMs = New-Object IO.MemoryStream (,[Text.Encoding]::ASCII.GetBytes($longReq))
T 'пульт: длинный текст с телефона не обрезается' ($rh.Invoke($null, @($longMs.PSObject.BaseObject)) -eq $longReq) $true

# --- задачи на сегодня естественным языком
$tp = $asm.GetType('Kapsula.Tasks').GetMethod('Parse')
$today = [DateTime]::new(2026, 11, 12)
$r = $tp.Invoke($null, @('купить хлеб, потом позвонить маме в 18:30', $today))
T 'задачи: две из одной фразы' $r.Count 2
T 'задачи: время у второй' ($r[1].Time) '18:30:00'
$r = $tp.Invoke($null, @('завтра отправить отчёт', $today))
T 'задачи: завтра' ($r[0].Day.ToString('yyyy-MM-dd')) '2026-11-13'

# --- умный буфер: тип записи
$ck = $asm.GetType('Kapsula.IslandWindow').GetMethod('ClipKind', [Reflection.BindingFlags]'NonPublic,Static')
$ci = $asm.GetType('Kapsula.ClipItem')
foreach ($c in @(@('https://kapsula.app/x', 2), @('#ff9f0a', 3), @('const x = () => { return 1; }', 4), @('просто текст', 1))) {
    $it = [Activator]::CreateInstance($ci); $ci.GetField('Text').SetValue($it, $c[0])
    T "буфер: тип «$($c[0])»" ($ck.Invoke($null, @($it))) $c[1]
}

# --- полка: фото «боком» поворачиваются по пометке EXIF
Add-Type -AssemblyName PresentationCore, WindowsBase
$ot = $asm.GetType('Kapsula.IslandWindow').GetMethod('OrientationTransform', [Reflection.BindingFlags]'NonPublic,Static')
T 'полка: EXIF 1 — без поворота' ($null -eq $ot.Invoke($null, @(1))) $true
T 'полка: EXIF 6 — на 90° по часовой' $ot.Invoke($null, @(6)).Angle 90
T 'полка: EXIF 8 — на 270°' $ot.Invoke($null, @(8)).Angle 270
$exifJpg = [IO.Path]::Combine([IO.Path]::GetTempPath(), 'kapsula-exif-' + [Guid]::NewGuid().ToString('N') + '.jpg')
$exifSrc = [System.Windows.Media.Imaging.BitmapSource]::Create(40, 20, 96, 96, [System.Windows.Media.PixelFormats]::Bgr32, $null, (New-Object byte[] (40 * 20 * 4)), 160)
$exifMd = New-Object System.Windows.Media.Imaging.BitmapMetadata('jpg'); $exifMd.SetQuery('/app1/ifd/{ushort=274}', [uint16]6)
$exifEnc = New-Object System.Windows.Media.Imaging.JpegBitmapEncoder; $exifEnc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($exifSrc, $null, $exifMd, $null))
$exifFs = [IO.File]::Create($exifJpg); $exifEnc.Save($exifFs); $exifFs.Close()
$exifImg = $asm.GetType('Kapsula.IslandWindow').GetMethod('LoadImage', [Reflection.BindingFlags]'NonPublic,Static').Invoke($null, @($exifJpg))
T 'полка: фото с пометкой EXIF 6 открывается повёрнутым' ("$($exifImg.PixelWidth)x$($exifImg.PixelHeight)") '20x40'
Remove-Item $exifJpg -ErrorAction SilentlyContinue

# --- буфер: отпечаток картинки для поиска дублей — по размеру и строкам кадра, а не по всем точкам (IslandWindow.ClipHash)
# $val — «надпись» 12×16 точек посередине снимка 1920×1080 (одна цифра в строке текста), -1 — без неё
function ClipPic([int]$w, [int]$h, [int]$val) {
    $stride = $w * 4
    $px = New-Object byte[] ($stride * $h)
    if ($val -ge 0) { for ($y = 530; $y -lt 546; $y++) { for ($x = 900; $x -lt 912; $x++) { $o = $y * $stride + $x * 4; $px[$o] = $val; $px[$o + 1] = $val; $px[$o + 2] = $val } } }
    [System.Windows.Media.Imaging.BitmapSource]::Create($w, $h, 96, 96, [System.Windows.Media.PixelFormats]::Bgr32, $null, $px, $stride)
}
function ClipHash($img) { (Call 'IslandWindow' 'ClipHash' @($img)).Result }
$chA = ClipHash (ClipPic 1920 1080 200)
T 'буфер: та же картинка ещё раз — тот же отпечаток' (ClipHash (ClipPic 1920 1080 200)) $chA
T 'буфер: поменялась одна цифра в строке текста посередине — другой отпечаток' ((ClipHash (ClipPic 1920 1080 90)) -ne $chA) $true
T 'буфер: без надписи — другой отпечаток' ((ClipHash (ClipPic 1920 1080 -1)) -ne $chA) $true
T 'буфер: те же точки, другой размер — другой отпечаток' ((ClipHash (ClipPic 200 100 -1)) -ne (ClipHash (ClipPic 100 200 -1))) $true
# одна картинка в разных форматах буфера (с альфа-каналом и без) — один отпечаток
$chPx = New-Object byte[] (64 * 4 * 48)
for ($i = 0; $i -lt 64 * 48; $i++) { $chPx[$i * 4] = [byte](($i * 7) % 256); $chPx[$i * 4 + 1] = [byte](($i * 3) % 256); $chPx[$i * 4 + 2] = 77; $chPx[$i * 4 + 3] = 255 }
$chBgr = [System.Windows.Media.Imaging.BitmapSource]::Create(64, 48, 96, 96, [System.Windows.Media.PixelFormats]::Bgr32, $null, $chPx, 256)
$chBgra = [System.Windows.Media.Imaging.BitmapSource]::Create(64, 48, 96, 96, [System.Windows.Media.PixelFormats]::Bgra32, $null, $chPx, 256)
T 'буфер: та же картинка с альфа-каналом — тот же отпечаток' (ClipHash $chBgra) (ClipHash $chBgr)

# --- батарея ноутбука: сколько осталось и значок заряда
$iwT = $asm.GetType('Kapsula.IslandWindow')
T 'уведомления: вчерашнее — с днём' ($iwT.GetMethod('NotifAgo', [Reflection.BindingFlags]'NonPublic,Static').Invoke($null, @((Get-Date).Date.AddDays(-1).AddHours(14).AddMinutes(5)))) 'вчера, 14:05'
# раньше — месяц словом и в родительном падеже, как в календаре: не «12 май» и не «12 ноя»
T 'уведомления: давнее — месяц словом' ($iwT.GetMethod('NotifAgo', [Reflection.BindingFlags]'NonPublic,Static').Invoke($null, @([datetime]'2025-05-12 14:05'))) '12 мая, 14:05'
T 'задачи: день недели со строчной' ($iwT.GetMethod('DayShort', [Reflection.BindingFlags]'NonPublic,Static').Invoke($null, @([datetime]'2026-11-16', [Globalization.CultureInfo]::GetCultureInfo('ru-RU')))) 'пн, 16 ноября'
# сокращение посередине годится и для заголовков окон: «|», «<», «"» не роняют его (Path.GetExtension больше не нужен)
T 'сокращение: заголовок окна с «|» не падает' ($asm.GetType('Kapsula.Ui').GetMethod('MiddleEllipsis').Invoke($null, @('Kapsula | GitHub — Google Chrome и ещё длинный хвост', 24))) 'Kapsula | GitHub…хвост'
$lt = $iwT.GetMethod('LeftText', [Reflection.BindingFlags]'NonPublic,Static')
T 'батарея: осталось минут' ($lt.Invoke($null, @(45))) '45 мин'
T 'батарея: осталось часов' ($lt.Invoke($null, @(92))) '1 ч 32 мин'
T 'батарея: с нулём в минутах' ($lt.Invoke($null, @(65))) '1 ч 05 мин'
T 'батарея: ровно часы' ($lt.Invoke($null, @(120))) '2 ч'
$bg = $iwT.GetMethod('BatGlyph', [Reflection.BindingFlags]'NonPublic,Static')
T 'батарея: значок 23%' ([int][char]"$($bg.Invoke($null, @(23, $false)))") 0xE852
T 'батарея: значок полной' ([int][char]"$($bg.Invoke($null, @(100, $false)))") 0xE83F
T 'батарея: значок пустой' ([int][char]"$($bg.Invoke($null, @(2, $false)))") 0xE850
T 'батарея: значок зарядки 95%' ([int][char]"$($bg.Invoke($null, @(95, $true)))") 0xEA93
T 'батарея: значок зарядки 41%' ([int][char]"$($bg.Invoke($null, @(41, $true)))") 0xE85E

# --- блок «Сеть» на «Главной»: скорость по-человечески
$rt = $iwT.GetMethod('Rate', [Reflection.BindingFlags]'NonPublic,Static')
T 'сеть: почти тишина' ($rt.Invoke($null, @([double]100))) '0 КБ/с'
T 'сеть: килобайты' ($rt.Invoke($null, @([double]51200))) '50 КБ/с'
T 'сеть: мегабайты' ($rt.Invoke($null, @([double]2516582.4))) '2,4 МБ/с'
T 'сеть: 999 КБ/с — ещё килобайты' ($rt.Invoke($null, @([double](999 * 1024)))) '999 КБ/с'
T 'сеть: с 1000 КБ/с — мегабайты' ($rt.Invoke($null, @([double](1000 * 1024)))) '1,0 МБ/с'

# --- Wi-Fi (Net.cs): разбор вывода netsh на русском и английском — Windows пишет его на своём языке, поэтому Wifi опирается
# на форму строк, а не на слова. Образцы — как у netsh; имя сети с «:», эмодзи и «—», скрытая сеть без имени, точка доступа
# с двумя частотами (берётся сильный сигнал), строки «Bss Load» с «%» в скобках. netsh здесь не запускается
$wifiNetsEn = @'

Interface name : Wi-Fi
There are 4 networks currently visible.

SSID 1 : HomeNet
    Network type            : Infrastructure
    Authentication          : WPA2-Personal
    Encryption              : CCMP
    BSSID 1                 : a4:2b:b0:11:22:33
         Signal             : 62%
         Radio type         : 802.11ac
         Band               : 5 GHz
         Channel            : 36
         Bss Load:
             Connected Stations:        3
             Channel Utilization:       38 (14 %)
             Medium Available Capacity: 0 (0 us/s)
         Basic rates (Mbps) : 6 12 24
         Other rates (Mbps) : 9 18 36 48 54
    BSSID 2                 : a4:2b:b0:11:22:34
         Signal             : 91%
         Radio type         : 802.11n
         Band               : 2.4 GHz
         Channel            : 6
         Basic rates (Mbps) : 1 2 5.5 11
         Other rates (Mbps) : 6 9 12 18 24 36 48 54

SSID 2 : Cafe: guests
    Network type            : Infrastructure
    Authentication          : Open
    Encryption              : None
    BSSID 1                 : 10:20:30:40:50:60
         Signal             : 40%
         Radio type         : 802.11n
         Band               : 2.4 GHz
         Channel            : 11

SSID 3 :
    Network type            : Infrastructure
    Authentication          : WPA2-Personal
    Encryption              : CCMP
    BSSID 1                 : 70:80:90:a0:b0:c0
         Signal             : 99%
         Radio type         : 802.11ax
         Band               : 5 GHz
         Channel            : 44

SSID 4 : Дом 🏠 — 5G
    Network type            : Infrastructure
    Authentication          : WPA3-Personal
    Encryption              : CCMP
    BSSID 1                 : de:ad:be:ef:00:01
         Signal             : 75%
         Radio type         : 802.11ax
         Band               : 5 GHz
         Channel            : 149
'@
$wifiNetsRu = @'

Имя интерфейса : Беспроводная сеть
В настоящее время видно сетей: 3.

SSID 1 : Кафе: гости
    Тип сети                : Инфраструктура
    Проверка подлинности    : Открыть
    Шифрование              : Нет
    BSSID 1                 : 10:20:30:40:50:60
         Сигнал             : 88%
         Тип радио          : 802.11n
         Диапазон           : 2,4 ГГц
         Канал              : 11
         Базовая скорость (Мбит/с) : 1 2 5.5 11
         Другие скорости (Мбит/с)  : 6 9 12 18 24 36 48 54

SSID 2 : Дом 🏠
    Тип сети                : Инфраструктура
    Проверка подлинности    : WPA2-Personal
    Шифрование              : CCMP
    BSSID 1                 : de:ad:be:ef:00:01
         Сигнал             : 54%
         Тип радио          : 802.11ac
         Диапазон           : 5 ГГц
         Канал              : 36

SSID 3 : Офис
    Тип сети                : Инфраструктура
    Проверка подлинности    : Открытая
    Шифрование              : Нет
    BSSID 1                 : 01:02:03:04:05:06
         Сигнал             : 30%
'@
function WifiNets([string]$text) { ((Call 'Wifi' 'ParseNetworks' @($text)).Result | ForEach-Object { "$($_.Ssid) $($_.Signal) $(if ($_.Secure) { 'с паролем' } else { 'открытая' })" }) -join ' | ' }
T 'wi-fi: сети по-английски — по силе сигнала, скрытая без имени пропущена' (WifiNets $wifiNetsEn) 'HomeNet 91 с паролем | Дом 🏠 — 5G 75 с паролем | Cafe: guests 40 открытая'
T 'wi-fi: сети по-русски — «Открыть» и «Открытая» без пароля' (WifiNets $wifiNetsRu) 'Кафе: гости 88 открытая | Дом 🏠 54 с паролем | Офис 30 открытая'
T 'wi-fi: вывод с переводами строк Windows (\r\n) — то же' (WifiNets $wifiNetsRu.Replace("`n", "`r`n")) (WifiNets $wifiNetsRu)
T 'wi-fi: сетей нет — пустой список' (WifiNets "`r`nИмя интерфейса : Беспроводная сеть`r`nВ настоящее время видно сетей: 0.`r`n") ''
$wifiIfEn = @'

There is 1 interface on the system:

    Name                   : Wi-Fi
    Description            : Intel(R) Wi-Fi 6 AX201 160MHz
    GUID                   : 5f3c2a10-1b2c-4d5e-8f90-a1b2c3d4e5f6
    Physical address       : 8c:c6:81:aa:bb:cc
    Interface type         : Primary
    State                  : connected
    SSID                   : Cafe: guests
    AP BSSID               : 10:20:30:40:50:60
    Band                   : 2.4 GHz
    Channel                : 11
    Network type           : Infrastructure
    Radio type             : 802.11n
    Authentication         : Open
    Cipher                 : None
    Connection mode        : Profile
    Receive rate (Mbps)    : 144.4
    Transmit rate (Mbps)   : 144.4
    Signal                 : 40%
    Profile                : Cafe: guests
    QoS MSCS Configured         : 0
    QoS Map Configured          : 0
    QoS Map Allowed by Policy   : 0

    Hosted network status  : Not available
'@
$wifiIfRu = @'

В системе 1 интерфейс:

    Имя                    : Беспроводная сеть
    Описание               : Intel(R) Wi-Fi 6 AX201 160MHz
    GUID                   : 5f3c2a10-1b2c-4d5e-8f90-a1b2c3d4e5f6
    Физический адрес       : 8c:c6:81:aa:bb:cc
    Тип интерфейса         : Основной
    Состояние              : подключено
    SSID                   : Дом 🏠
    BSSID                  : de:ad:be:ef:00:01
    Тип сети               : Инфраструктура
    Тип радио              : 802.11ac
    Проверка подлинности   : WPA2-Personal
    Шифр                   : CCMP
    Режим подключения      : Автоматическое подключение
    Канал                  : 36
    Скорость приема (Мбит/с)    : 866.7
    Скорость передачи (Мбит/с)  : 866.7
    Сигнал                 : 54%
    Профиль                : Дом 🏠

    Состояние размещенной сети  : Недоступно
'@
$wifiIfOff = @'

There is 1 interface on the system:

    Name                   : Wi-Fi
    Description            : Intel(R) Wi-Fi 6 AX201 160MHz
    GUID                   : 5f3c2a10-1b2c-4d5e-8f90-a1b2c3d4e5f6
    Physical address       : 8c:c6:81:aa:bb:cc
    Interface type         : Primary
    State                  : disconnected
    Radio status           : Hardware On
                             Software On

    Hosted network status  : Not available
'@
T 'wi-fi: текущая сеть по-английски — имя с «:» целиком, «AP BSSID» не путается с SSID' (Call 'Wifi' 'ParseCurrent' @($wifiIfEn)).Result 'Cafe: guests'
T 'wi-fi: текущая сеть по-русски — с эмодзи' (Call 'Wifi' 'ParseCurrent' @($wifiIfRu.Replace("`n", "`r`n"))).Result 'Дом 🏠'
T 'wi-fi: не подключено — текущей сети нет' ($null -eq (Call 'Wifi' 'ParseCurrent' @($wifiIfOff)).Result) $true
$wifiProfEn = @'

Profiles on interface Wi-Fi:

Group policy profiles (read only)
---------------------------------
    <None>

User profiles
-------------
    All User Profile     : HomeNet
    All User Profile     : Cafe: guests
    All User Profile     : Дом 🏠 — 5G
'@
$wifiProfRu = @'

Профили интерфейса Беспроводная сеть:

Профили групповой политики (только чтение)
---------------------------------
    <Нет>

Профили пользователей
---------------------
    Все профили пользователей     : Кафе: гости
    Все профили пользователей     : Дом 🏠
'@
T 'wi-fi: сохранённые сети по-английски' ((Call 'Wifi' 'ParseProfiles' @($wifiProfEn)).Result -join ' | ') 'HomeNet | Cafe: guests | Дом 🏠 — 5G'
T 'wi-fi: сохранённые сети по-русски' ((Call 'Wifi' 'ParseProfiles' @($wifiProfRu.Replace("`n", "`r`n"))).Result -join ' | ') 'Кафе: гости | Дом 🏠'

# --- тексты песен (Media.cs, Lyrics.Parse): формат LRC — метка [мм:сс.сс] перед строкой
$lyP = $asm.GetType('Kapsula.Lyrics').GetMethod('Parse', [Reflection.BindingFlags]'NonPublic,Static')
function Lrc($s) { $a = New-Object object[] 1; $a[0] = $s; $r = $lyP.Invoke($null, $a); if ($null -eq $r) { return 'нет' }; ($r | ForEach-Object { "$($_.T) $($_.Text)" }) -join ' | ' }
$lrcText = "[ti:Песня]`n[ar:Исполнитель]`n[length: 03:20]`n[00:12.50]Первая строка`r`n[00:05.00][00:30.00]  Припев  `n[01:02,50]`n[00:20.123]Вторая: с двоеточием`nстрока без метки`n"
T 'тексты: по времени, несколько меток в строке, «,» в долях секунды, пустая строка — «♪», служебные метки пропущены' (Lrc $lrcText) '5 Припев | 12.5 Первая строка | 20.123 Вторая: с двоеточием | 30 Припев | 62.5 ♪'
T 'тексты: минуты больше часа' (Lrc '[75:01]Долгий трек') '4501 Долгий трек'
T 'тексты: текста нет' (Lrc $null) 'нет'
T 'тексты: пустой текст' (Lrc '') 'нет'
T 'тексты: ни одной метки времени (несинхронный текст)' (Lrc "просто слова`nбез меток") 'нет'

# --- Подключён ли Discord (сборку ставит core.txt, Kapsula только смотрит): отметка kapsula.txt и наша сборка в Vencord\dist
$db = $asm.GetType('Kapsula.DiscordBuild')
$tmp = Join-Path $env:TEMP ('kapsula-db-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $tmp | Out-Null
try {
    $ci = $db.GetMethod('ConnectedIn')
    T 'discord: пустая папка — не подключено' ($ci.Invoke($null, @([string]$tmp))) $false
    Set-Content (Join-Path $tmp 'renderer.js') '// official vencord'
    Set-Content (Join-Path $tmp 'kapsula.txt') 'Maska'
    T 'discord: отметка есть, сборка официальная — не подключено' ($ci.Invoke($null, @([string]$tmp))) $false
    Set-Content (Join-Path $tmp 'renderer.js') '// build "Maska" plugin'
    T 'discord: сборка Maska с отметкой — подключено' ($ci.Invoke($null, @([string]$tmp))) $true
    Set-Content (Join-Path $tmp 'renderer.js') '// build "Kapsula" plugin'
    T 'discord: прежняя сборка Kapsula с отметкой — подключено' ($ci.Invoke($null, @([string]$tmp))) $true
    Remove-Item (Join-Path $tmp 'kapsula.txt')
    T 'discord: наша сборка без отметки — не подключено' ($ci.Invoke($null, @([string]$tmp))) $false
} finally {
    Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
}

# --- Задачи с датами на «Сегодня»: дата словами и цифрами (сегодня — среда, 11 ноября 2026)
$tk = $asm.GetType('Kapsula.Tasks'); $wed = [datetime]'2026-11-11'
function TP([string]$s) {
    $r = $tk.GetMethod('Parse').Invoke($null, @($s, $wed))
    ($r | ForEach-Object { $_.Day.ToString('yyyy-MM-dd') + ' ' + $(if ($null -ne $_.Time) { ([TimeSpan]$_.Time).ToString('hh\:mm') } else { '-' }) + ' ' + $_.Text + $(if ($_.Repeat) { ' [' + $_.Repeat + ']' } else { '' }) }) -join ' | '
}
# повторяющиеся задачи
T 'повтор: каждый понедельник в 10' (TP 'каждый понедельник в 10 планёрка') '2026-11-16 10:00 Планёрка [w:0]'
T 'повтор: ежедневно в 9' (TP 'ежедневно в 9 зарядка') '2026-11-11 09:00 Зарядка [d]'
T 'повтор: по будням' (TP 'по будням в 8 будильник') '2026-11-11 08:00 Будильник [wd]'
T 'повтор: по выходным' (TP 'по выходным уборка') '2026-11-14 - Уборка [we]'
T 'повтор: по понедельникам и средам' (TP 'по понедельникам и средам бассейн') '2026-11-11 - Бассейн [w:0,2]'
T 'повтор: каждую пятницу' (TP 'каждую пятницу отчёт') '2026-11-13 - Отчёт [w:4]'
T 'повтор: каждое 15-е число' (TP 'каждое 15-е число квартплата') '2026-11-15 - Квартплата [m:15]'
T 'повтор: каждый месяц 1-го' (TP 'каждый месяц 1-го счета') '2026-12-01 - Счета [m:1]'
T 'повтор: каждую неделю' (TP 'каждую неделю созвон с мамой') '2026-11-11 - Созвон с мамой [w:2]'
$nd = $tk.GetMethod('NextDay')
T 'повтор: 31-е в ноябре — последний день' ($nd.Invoke($null, @('m:31', [datetime]'2026-11-20')).ToString('yyyy-MM-dd')) '2026-11-30'
T 'повтор: после воскресенья — понедельник' ($nd.Invoke($null, @('w:0', [datetime]'2026-11-15')).ToString('yyyy-MM-dd')) '2026-11-16'
T 'повтор: подпись' ($tk.GetMethod('RepeatLabel').Invoke($null, @('w:0,2'))) 'по пн, ср'
# «Когда-нибудь» — задачи без дня
T 'когда-нибудь: без дня' (TP 'когда-нибудь выучить испанский') '9999-12-31 - Выучить испанский'
T 'когда-нибудь: без даты' (TP 'купить новый стол без даты') '9999-12-31 - Купить новый стол'
# шаги в заметке к задаче
$sc = $tk.GetMethod('StepCount'); $scArgs = @("Паспорт и билеты`n- билеты`n✓ зарядка`n[ ] вода`n-5 градусов — не шаг", 0)
$total = $sc.Invoke($null, $scArgs)
T 'шаги: сколько и сколько сделано' ("$($scArgs[1])/$total") '1/3'
T 'шаги: отметить' ($tk.GetMethod('StepToggle').Invoke($null, @('  - билеты'))) '  ✓ билеты'
T 'шаги: снять отметку' ($tk.GetMethod('StepToggle').Invoke($null, @('[x] вода'))) '- вода'
T 'шаги: обычная строка не меняется' ($tk.GetMethod('StepToggle').Invoke($null, @('Паспорт и билеты'))) 'Паспорт и билеты'
T 'задачи: в пятницу' (TP 'в пятницу отчёт') '2026-11-13 - Отчёт'
T 'задачи: во вторник в 10' (TP 'во вторник в 10 врач') '2026-11-17 10:00 Врач'
T 'задачи: «в среду» в среду — следующая' (TP 'в среду созвон') '2026-11-18 - Созвон'
T 'задачи: в следующую пятницу' (TP 'в следующую пятницу дедлайн') '2026-11-20 - Дедлайн'
T 'задачи: в следующий понедельник' (TP 'в следующий понедельник планёрка') '2026-11-16 - Планёрка'
T 'задачи: к пятнице' (TP 'к пятнице презентация') '2026-11-13 - Презентация'
T 'задачи: пт в 18' (TP 'пт в 18 кино') '2026-11-13 18:00 Кино'
T 'задачи: в 10 утра в пятницу' (TP 'в 10 утра в пятницу зал') '2026-11-13 10:00 Зал'
T 'задачи: «среда» как слово — не день' (TP 'настроить среду разработки') '2026-11-11 - Настроить среду разработки'
T 'задачи: через 3 дня' (TP 'через 3 дня ремонт') '2026-11-14 - Ремонт'
T 'задачи: через неделю' (TP 'через неделю отпуск') '2026-11-18 - Отпуск'
T 'задачи: через пару дней' (TP 'через пару дней позвонить маме') '2026-11-13 - Позвонить маме'
T 'задачи: 15 ноября' (TP '15 ноября день рождения') '2026-11-15 - День рождения'
T 'задачи: 1 января — следующий год' (TP 'праздник 1 января') '2027-01-01 - Праздник'
T 'задачи: в 10 мая — прошло, значит следующий год' (TP 'в 10 мая отпуск') '2027-05-10 - Отпуск'
T 'задачи: на 20.11' (TP 'билеты на 20.11') '2026-11-20 - Билеты'
T 'задачи: 25.12.2026' (TP 'ёлка 25.12.2026') '2026-12-25 - Ёлка'
T 'задачи: на выходных' (TP 'уборка на выходных') '2026-11-14 - Уборка'
T 'задачи: 14.30 — время, не дата' (TP 'в 14.30 созвон') '2026-11-11 14:30 Созвон'
T 'задачи: две задачи через «потом»' (TP 'отчёт, потом в 14:00 созвон') '2026-11-11 - Отчёт | 2026-11-11 14:00 Созвон'
T 'задачи: завтра в 9' (TP 'завтра в 9 спортзал') '2026-11-12 09:00 Спортзал'
T 'задачи: запятая перед временем и днём' (TP 'в 14:00 созвон, в пятницу отчёт') '2026-11-11 14:00 Созвон | 2026-11-13 - Отчёт'
T 'задачи: запятая перед днём недели' (TP 'в чт в 19 кино, в сб спортзал') '2026-11-12 19:00 Кино | 2026-11-14 - Спортзал'
T 'задачи: обычная запятая — одна задача' (TP 'купить молоко, хлеб') '2026-11-11 - Купить молоко, хлеб'
T 'задачи: день до запятой — для дела после неё' (TP 'каждый понедельник, в 10 планёрка') '2026-11-16 10:00 Планёрка [w:0]'
T 'задачи: только время — задачи нет' (TP 'завтра в 10') ''
T 'задачи: день и время после запятой — к делу перед ней' (TP 'позвонить маме, завтра в 10') '2026-11-12 10:00 Позвонить маме'
T 'задачи: время после запятой' (TP 'сходить в магазин, в 5 вечера') '2026-11-11 17:00 Сходить в магазин'
T 'задачи: день недели после запятой' (TP 'стрижка, в пятницу') '2026-11-13 - Стрижка'
T 'задачи: «через 2 дня» после запятой' (TP 'отчёт, через 2 дня;') '2026-11-13 - Отчёт'
# время с минутами и «вечера», «ночи», «дня»; день отсчёта «когда-нибудь» — от сегодняшнего дня
T 'задачи: в 7:30 вечера' (TP 'в 7:30 вечера кино') '2026-11-11 19:30 Кино'
T 'задачи: в 7.30 вечера' (TP 'в 7.30 вечера кино') '2026-11-11 19:30 Кино'
T 'задачи: в 12:00 ночи' (TP 'в 12:00 ночи звонок') '2026-11-11 00:00 Звонок'
T 'задачи: в 2:15 дня' (TP 'обед в 2:15 дня') '2026-11-11 14:15 Обед'
$sd = $tk.GetField('Someday').GetValue($null); $r = $tk.GetMethod('Parse').Invoke($null, @('завтра спорт', $sd))
T 'задачи: «завтра» от «когда-нибудь» — от сегодняшнего дня' ($r[0].Day.ToString('yyyy-MM-dd')) ((Get-Date).Date.AddDays(1).ToString('yyyy-MM-dd'))
$r = $tk.GetMethod('Parse').Invoke($null, @('в пятницу отчёт', $sd))
T 'задачи: день недели от «когда-нибудь» — без ошибки' ($r[0].Day -lt $sd -and $r[0].Day -gt (Get-Date).Date) $true

# --- Вид «Неделя»: понедельник недели, подпись диапазона, будущие разы повторяющихся задач
$sf = [Reflection.BindingFlags]'NonPublic,Static'
$wo = $iwT.GetMethod('WeekOf', $sf)
T 'неделя: суббота — с понедельника' ($wo.Invoke($null, @([datetime]'2026-11-14 18:30')).ToString('yyyy-MM-dd')) '2026-11-09'
T 'неделя: воскресенье — та же неделя' ($wo.Invoke($null, @([datetime]'2026-11-15')).ToString('yyyy-MM-dd')) '2026-11-09'
T 'неделя: понедельник — сам' ($wo.Invoke($null, @([datetime]'2026-11-16')).ToString('yyyy-MM-dd')) '2026-11-16'
$wr = $iwT.GetMethod('WeekRange', $sf); $ru = [Globalization.CultureInfo]::GetCultureInfo('ru-RU'); $yr = (Get-Date).Year
T 'неделя: подпись в одном месяце' ($wr.Invoke($null, @([datetime]"$yr-03-02", $ru))) '2–8 марта'
T 'неделя: подпись через месяц' ($wr.Invoke($null, @([datetime]"$yr-03-28", $ru))) '28 марта – 3 апреля'
T 'неделя: подпись через год' ($wr.Invoke($null, @([datetime]'2030-12-28', $ru))) '28 декабря 2030 – 3 января 2031'
$ro = $iwT.GetMethod('RepeatsOn', $sf)
function RT([string]$repeat, [string]$day, [string]$on, [string]$today) {
    $t = [Activator]::CreateInstance($asm.GetType('Kapsula.DayTask'))
    $t.GetType().GetField('Repeat').SetValue($t, $repeat); $t.GetType().GetField('Day').SetValue($t, [datetime]$day)
    $ro.Invoke($null, @($t, [datetime]$on, [datetime]$today))
}
T 'неделя: «пн и ср» — бледно в среду' (RT 'w:0,2' '2026-11-16' '2026-11-18' '2026-11-14') $true
T 'неделя: «пн и ср» — не в четверг' (RT 'w:0,2' '2026-11-16' '2026-11-19' '2026-11-14') $false
T 'неделя: ближайший раз — обычной задачей, не бледной' (RT 'd' '2026-11-14' '2026-11-14' '2026-11-14') $false
T 'неделя: каждый день — завтра бледно' (RT 'd' '2026-11-14' '2026-11-15' '2026-11-14') $true
T 'неделя: просроченная повторяющаяся — не в прошедшие дни' (RT 'd' '2026-11-11' '2026-11-13' '2026-11-14') $false
T 'неделя: обычная задача не повторяется' (RT '' '2026-11-14' '2026-11-15' '2026-11-14') $false

# --- «Всё на сегодня сделано»: сегодняшние разы повторяющихся задач
$dc = $iwT.GetMethod('DayCount', $sf)
T 'праздник: счётчик за сегодня' ($dc.Invoke($null, @('20261114:3', '20261114'))) 3
T 'праздник: вчерашний счётчик не в счёт' ($dc.Invoke($null, @('20261113:5', '20261114'))) 0
T 'праздник: счётчика ещё нет' ($dc.Invoke($null, @('', '20261114'))) 0
T 'праздник: испорченный счётчик — ноль' ($dc.Invoke($null, @('20261114:abc', '20261114'))) 0

# --- задачи в настройках (Tasks.ToStore, FromStore — то, что пишут Save и читает Load): задачи через «¦», поля через «~»,
# переводы строк заметки — «¶». Свои «~» и «¦» в тексте и заметке строку не ломают. Только строки: настоящие настройки не трогаются
$tkFrom = $tk.GetMethod('FromStore'); $tkTo = $tk.GetMethod('ToStore'); $tkDay = [datetime]'2026-12-15'
function TkFrom([string]$s) { return ,($tkFrom.Invoke($null, @($s, $tkDay))) }   # список — без разворачивания
function TkTo($list) { $a = New-Object object[] 2; $a[0] = $list.PSObject.BaseObject; $a[1] = $tkDay; return $tkTo.Invoke($null, $a) }
function TkSet($t, $field, $value) { $t.GetType().GetField($field).SetValue($t, $value) }
function TkLine($t) { $t.Id + ' ' + $(if ($t.Done) { 'сделана' } else { 'нет' }) + ' ' + $t.Day.ToString('yyyy-MM-dd') + ' ' + $(if ($null -ne $t.Time) { ([TimeSpan]$t.Time).ToString('hh\:mm') } else { '-' }) + ' ' + $t.Text + ' [' + $t.Repeat + '] {' + $t.Note.Replace("`n", '/') + '}' }
$tkSeed = 'a1~0~20261215~0930~Созвон~~Взять ноутбук¶и зарядку¦b2~1~20261214~~Отчёт¦c3~0~20261201~~Две недели назад¦d4~0~20261208~1000~Планёрка~w:0¦e5~0~20261130~~Пятнадцать дней назад~¦f6~0~2026-12-15~~Битая дата¦g7~0~20261216¦h8~0~99991231~~Когда-нибудь'
$tkL = TkFrom $tkSeed
T 'задачи: из настроек — битые записи пропущены' $tkL.Count 6
T 'задачи: из настроек — время, заметка с переводом строки, сделанная' ((TkLine $tkL[0]) + ' | ' + (TkLine $tkL[1])) 'a1 нет 2026-12-15 09:30 Созвон [] {Взять ноутбук/и зарядку} | b2 сделана 2026-12-14 - Отчёт [] {}'
T 'задачи: повторяющаяся из прошлого — на ближайший раз (понедельник)' (TkLine $tkL[3]) 'd4 нет 2026-12-21 10:00 Планёрка [w:0] {}'
T 'задачи: «когда-нибудь» — с датой 31.12.9999' (TkLine $tkL[5]) 'h8 нет 9999-12-31 - Когда-нибудь [] {}'
TkSet $tkL[0] 'Text' 'Купить ~ хлеб ¦ молоко'
TkSet $tkL[0] 'Note' "шаг 1 ~ потом¦ещё`r`nвторая строка`nтретья"
$tkS = TkTo $tkL
T 'задачи: в настройки — старше двух недель без повтора не пишется, «~» и «¦» — «-» и «|», переводы строк — «¶»' $tkS 'a1~0~20261215~0930~Купить - хлеб | молоко~~шаг 1 - потом|ещё¶вторая строка¶третья¦b2~1~20261214~~Отчёт¦c3~0~20261201~~Две недели назад¦d4~0~20261221~1000~Планёрка~w:0¦h8~0~99991231~~Когда-нибудь'
T 'задачи: в настройки — одной строкой (Store.Format заменил бы переводы строк пробелами)' ($tkS.Contains("`n") -or $tkS.Contains("`r")) $false
$tkL2 = TkFrom $tkS
T 'задачи: туда и обратно — заметка со своими «~», «¦» и тремя строками' (TkLine $tkL2[0]) 'a1 нет 2026-12-15 09:30 Купить - хлеб | молоко [] {шаг 1 - потом|ещё/вторая строка/третья}'
T 'задачи: туда и обратно — остальные как были' ((@($tkL2 | Select-Object -Skip 1) | ForEach-Object { TkLine $_ }) -join ' | ') ((@($tkL | Select-Object -Skip 1 | Where-Object { $_.Id -ne 'e5' }) | ForEach-Object { TkLine $_ }) -join ' | ')
T 'задачи: настроек ещё нет — пусто' (TkFrom '').Count 0

# --- Погладить зверька: курсор ходит над ним туда-сюда (каждые 33 мс, как опрос острова)
$stT = $asm.GetType('Kapsula.Stroke')
function StrokeRun([scriptblock]$path, [int]$need) {
    $s = [Activator]::CreateInstance($stT); $mv = $stT.GetMethod('Move')
    for ($i = 0; $i -lt 60; $i++) {
        $t = $i * 33; $p = & $path $t
        if ($mv.Invoke($s, @([double]$p[0], [double]$p[1], [double]8, $need, (100000 + $t)))) { return $true }
    }
    $false
}
T 'гладить: туда-сюда — гладят' (StrokeRun { param($t) @((100 + 30 * [math]::Sin($t / 1000 * [math]::PI * 2 * 2)), 50) } 2) $true
T 'гладить: вверх-вниз — тоже' (StrokeRun { param($t) @(100, (50 + 25 * [math]::Sin($t / 1000 * [math]::PI * 2 * 2))) } 2) $true
T 'гладить: провели мимо — нет' (StrokeRun { param($t) @((100 + $t * 0.3), 50) } 2) $false
T 'гладить: дрожь руки — нет' (StrokeRun { param($t) @((100 + 2 * [math]::Sin($t / 1000 * [math]::PI * 2 * 4)), 50) } 2) $false
T 'гладить: один разворот (подвели и ушли) — нет' (StrokeRun { param($t) @((100 + 30 * [math]::Sin([math]::Min($t, 700) / 700 * [math]::PI)), 50) } 2) $false

# --- колёсико над карточкой: глушится только хвост жеста — и тогда, когда счётчик Windows ушёл в минус
$wm = $iwT.GetMethod('WheelMuted', $sf)
T 'колёсико: сразу после жеста над карточкой глушится' ($wm.Invoke($null, @([int]1450, [int]1000))) $true
T 'колёсико: через полсекунды после жеста снова работает' ($wm.Invoke($null, @([int]1450, [int]1500))) $false
T 'колёсико: без жеста не глушится и после 25 дней работы Windows' ($wm.Invoke($null, @([int]0, [int]-1000000000))) $false
T 'колёсико: давний жест не глушит' ($wm.Invoke($null, @([int]-2000000000, [int]2000000000))) $false
T 'колёсико: жест на переходе счётчика через край — глушится' ($wm.Invoke($null, @([int]-2147483448, [int]2147483447))) $true

# --- Время звонка: после часа — с часами, как на iPhone
$cc = $iwT.GetMethod('CallClock', $sf)
T 'звонок: секунды' ($cc.Invoke($null, @([TimeSpan]::FromSeconds(7)))) '0:07'
T 'звонок: минуты' ($cc.Invoke($null, @([TimeSpan]::FromSeconds(754)))) '12:34'
T 'звонок: больше часа — с часами' ($cc.Invoke($null, @([TimeSpan]::FromSeconds(3923)))) '1:05:23'
T 'звонок: сутки' ($cc.Invoke($null, @([TimeSpan]::FromHours(25.5)))) '25:30:00'

# --- «Не засыпать»: команда в строке острова и на сколько
$ap = $iwT.GetMethod('AwakeParse', $sf)
function AP([string]$q) { $a = [object[]]@($q, [TimeSpan]::Zero); $ok = $ap.Invoke($null, $a); if (-not $ok) { return 'нет' }; if ($a[1] -eq [TimeSpan]::Zero) { return 'пока не выключат' }; return ([string]$a[1].TotalMinutes) + ' мин' }
T 'не засыпать: просто' (AP 'не засыпать') 'пока не выключат'
T 'не засыпать: на 2 часа' (AP 'не засыпать 2 ч') '120 мин'
T 'не засыпать: «на 30 минут»' (AP 'Не засыпай на 30 минут') '30 мин'
T 'не засыпать: кофе 45 мин' (AP 'кофе 45 мин') '45 мин'
T 'не засыпать: caffeinate 2h' (AP 'caffeinate 2h') '120 мин'
T 'не засыпать: «кофейня» — не команда' (AP 'кофейня') 'нет'
T 'не засыпать: «кофе с молоком» — не команда' (AP 'кофе с молоком') 'нет'

# --- «Запустить таймер на …», «Не засыпать на …»: словами и в падеже после «на»; число не отрывается от слова
$nb = [string][char]0xA0
$spw = $iwT.GetMethod('SpanWords', $sf)
T 'на сколько: 1 минуту' ($spw.Invoke($null, @([TimeSpan]::FromMinutes(1)))) ('1' + $nb + 'минуту')
T 'на сколько: 21 минуту' ($spw.Invoke($null, @([TimeSpan]::FromMinutes(21)))) ('21' + $nb + 'минуту')
T 'на сколько: 2 минуты' ($spw.Invoke($null, @([TimeSpan]::FromMinutes(2)))) ('2' + $nb + 'минуты')
T 'на сколько: 11 минут' ($spw.Invoke($null, @([TimeSpan]::FromMinutes(11)))) ('11' + $nb + 'минут')
T 'на сколько: 1 час 30 минут' ($spw.Invoke($null, @([TimeSpan]::FromMinutes(90)))) ('1' + $nb + 'час 30' + $nb + 'минут')
T 'на сколько: 45 секунд' ($spw.Invoke($null, @([TimeSpan]::FromSeconds(45)))) ('45' + $nb + 'секунд')

# --- число со словом: 1 файл, 2 файла, 5 файлов, 11 файлов, 21 файл, 22 файла, 111 файлов; тысячи — узким неразрывным пробелом
$pl = $iwT.GetMethod('Plural', $sf)
foreach ($c in @(@(1, 'файл'), @(2, 'файла'), @(5, 'файлов'), @(11, 'файлов'), @(21, 'файл'), @(22, 'файла'), @(111, 'файлов'))) {
    T "число: $($c[0]) $($c[1])" ($pl.Invoke($null, @([int]$c[0], 'файл', 'файла', 'файлов'))) ([string]$c[0] + $nb + $c[1])
}
T 'число: 1 284 раза' ($pl.Invoke($null, @([int]1284, 'раз', 'раза', 'раз'))) ('1' + [char]0x202F + '284' + $nb + 'раза')
T 'тысячи: узкий неразрывный пробел' ((Call 'TextTools' 'Thousands' @([long]1284)).Result) ('1' + [char]0x202F + '284')

# --- звонок: название программы в карточке («WhatsApp», «Яндекс»); T сравнивает без учёта регистра, поэтому -ceq
$pr = $iwT.GetMethod('Pretty', $sf)
T 'звонок: WhatsApp — с большой A' (($pr.Invoke($null, @('whatsapp'))) -ceq 'WhatsApp') $true
T 'звонок: Яндекс — по-русски' ($pr.Invoke($null, @('yandex'))) 'Яндекс'
T 'звонок: Edge, а не Msedge' ($pr.Invoke($null, @('msedge'))) 'Edge'
T 'звонок: Zoom — с большой буквы' (($pr.Invoke($null, @('zoom'))) -ceq 'Zoom') $true

# --- сокращение текста не режет эмодзи пополам: ни «…» посередине, ни подсказка на 600 знаков
$emo = [char]::ConvertFromUtf32(0x1F600)
$me = $asm.GetType('Kapsula.Ui').GetMethod('MiddleEllipsis').Invoke($null, @(($emo * 12), 7))
T 'сокращение: эмодзи целые' ($me) ($emo + $emo + '…')
$tt = $iwT.GetMethod('TipText', $sf).Invoke($null, @(('a' * 598) + $emo + ('b' * 10)))
T 'подсказка: эмодзи на границе 600 знаков не режется' ($tt.Length.ToString() + ' ' + [char]::IsHighSurrogate($tt[$tt.Length - 2])) '599 False'

# --- строка команд: команда — само слово или его начало, а не любое слово с тем же началом («блокнот» не блокирует компьютер)
$hk = $iwT.GetMethod('HasKey', [Reflection.BindingFlags]'NonPublic,Static')
$lockKeys = [string[]]@('заблокировать', 'заблокируй', 'блокировка', 'блокировать', 'lock')
T 'команды: «блокнот» — не блокировка компьютера' ($hk.Invoke($null, @('блокнот', $lockKeys))) $false
T 'команды: начало слова «забл» — блокировка' ($hk.Invoke($null, @('забл', $lockKeys))) $true
T 'команды: «lock screen» — блокировка' ($hk.Invoke($null, @('lock screen', $lockKeys))) $true
T 'команды: «светлана» — не светлая тема' ($hk.Invoke($null, @('светлана', [string[]]@('светлая тема', 'светлый режим', 'light')))) $false
T 'команды: «lightroom» — не светлая тема' ($hk.Invoke($null, @('lightroom', [string[]]@('светлая тема', 'светлый режим', 'light')))) $false
T 'команды: «записки» — не запись экрана' ($hk.Invoke($null, @('записки', [string[]]@('запись экрана', 'записать экран', 'видеозапись', 'record')))) $false
T 'команды: «запись» — запись экрана' ($hk.Invoke($null, @('запись', [string[]]@('запись экрана', 'записать экран', 'видеозапись', 'record')))) $true
T 'команды: «голосование» — не диктовка' ($hk.Invoke($null, @('голосование', [string[]]@('диктовка', 'диктовать', 'голосовой ввод', 'голос', 'voice')))) $false
T 'команды: «ии привет» — чат' ($hk.Invoke($null, @('ии привет', [string[]]@('чат', 'claude', 'клод', 'ии')))) $true

# --- ярлыки: из перетащенного текста закрепляется только первая ссылка, без знаков препинания в конце
$dl = $iwT.GetMethod('DroppedLink', [Reflection.BindingFlags]'NonPublic,Static')
T 'ярлыки: ссылка и слова после неё' ($dl.Invoke($null, @('https://example.com is down'))) 'https://example.com'
T 'ярлыки: запятая после ссылки' ($dl.Invoke($null, @('https://example.com,'))) 'https://example.com'
T 'ярлыки: две ссылки строками — первая' ($dl.Invoke($null, @("https://a.com`r`nhttps://b.com"))) 'https://a.com'
T 'ярлыки: скобка и точка из текста вокруг' ($dl.Invoke($null, @('https://example.com/page).'))) 'https://example.com/page'
T 'ярлыки: своя скобка в ссылке остаётся' ($dl.Invoke($null, @('https://ru.wikipedia.org/wiki/Python_(язык)'))) 'https://ru.wikipedia.org/wiki/Python_(язык)'
T 'ярлыки: «https://» без адреса — не ссылка' ($null -eq $dl.Invoke($null, @('https://'))) $true
T 'ярлыки: обычный текст — не ссылка' ($null -eq $dl.Invoke($null, @('просто текст'))) $true

# --- клавиши: подпись сочетания в настройках
T 'клавиши: подпись сочетания Ctrl+Alt+G' ($asm.GetType('Kapsula.IslandWindow').GetMethod('HotText').Invoke($null, @([uint32]3, [uint32]0x47))) 'Ctrl+Alt+G'
T 'клавиши: выключенное сочетание' ($asm.GetType('Kapsula.IslandWindow').GetMethod('HotText').Invoke($null, @([uint32]3, [uint32]0))) 'Отключено'

# --- Зверёк — главное: своя вкладка сразу после «Главной», первый раздел настроек, лапка
$pp = $iwT.GetField('PPet', $sf).GetValue($null)
$tg = $iwT.GetField('TabGroups', $sf).GetValue($null)
$own = $false; foreach ($g in $tg) { if ($g.Length -eq 1 -and $g[0] -eq $pp) { $own = $true } }
T 'вкладки: у зверька своя группа' $own $true
T 'вкладки: зверёк сразу после «Главной»' ([int]$tg[1][0]) ([int]$pp)
$to = $iwT.GetField('TabOrder', $sf).GetValue($null)
T 'вкладки: каждая страница в порядке один раз' (@($to | Sort-Object -Unique).Count) 12
T 'вкладки: номера страниц подряд, без пустых мест' (($to | Measure-Object -Maximum).Maximum) ($to.Length - 1)
$swT = $asm.GetType('Kapsula.SettingsWindow')
$so = $swT.GetField('SectionOrder', $sf).GetValue($null)
T 'настройки: «Зверёк» — первый раздел' $so[0] 'Зверёк'
$sg = $swT.GetField('SectionGlyphs', $sf).GetValue($null); $sh = $swT.GetField('SectionHints', $sf).GetValue($null); $sc = $swT.GetField('SectionColors', $sf).GetValue($null)
T 'настройки: у каждого раздела значок, подсказка и цвет' (($so.Length -eq $sg.Length) -and ($so.Length -eq $sh.Length) -and ($so.Length -eq $sc.Length)) $true
T 'настройки: пустого раздела «Главная» нет' ($so -contains 'Главная') $false
T 'настройки: подсказки разделов не сдвинулись' ($sh[[array]::IndexOf($so, 'Музыка')]) 'Плеер, край, тексты песен и оценки'
T 'настройки: подсказка «Приватности» — на своём месте' ($sh[[array]::IndexOf($so, 'Приватность')]) 'Камера и микрофон, пароли и чем делиться'
$tm = $swT.GetMethod('Times', $sf)
T 'гладили: 1 раз' ($tm.Invoke($null, @(1))) 'раз'
T 'гладили: 3 раза' ($tm.Invoke($null, @(3))) 'раза'
T 'гладили: 12 раз' ($tm.Invoke($null, @(12))) 'раз'
T 'гладили: 22 раза' ($tm.Invoke($null, @(22))) 'раза'
$pg = $asm.GetType('Kapsula.Ui').GetProperty('PawGeometry', [Reflection.BindingFlags]'Public,Static').GetValue($null, $null)
T 'лапка: рисунок 9×8' ('{0}x{1}' -f $pg.Bounds.Width, $pg.Bounds.Height) '9x8'

# --- превью в настройках: мини-плеер только у строк про текст песни
$pk = $asm.GetType('Kapsula.SettingsWindow').GetMethod('PreviewKindFor', [Reflection.BindingFlags]'NonPublic,Static')
T 'превью: «Скрывать текст уведомлений» — не мини-плеер' ($pk.Invoke($null, @('Скрывать текст уведомлений'))) -1
T 'превью: «Сдвиг текста песни» — мини-плеер' ($pk.Invoke($null, @('Сдвиг текста песни'))) 2
T 'превью: «Тексты песен» — мини-плеер' ($pk.Invoke($null, @('Тексты песен'))) 2

# --- Демо-режим: на снимках только выдуманное
$dw = $iwT.GetMethod('DemoWeather', $sf).Invoke($null, @())
T 'демо: погода — 12 часов и 7 дней' ('{0}/{1}' -f $dw.Hours.Count, $dw.Days.Count) '12/7'
T 'демо: прогноз начинается с «Сегодня»' $dw.Days[0][0] 'Сегодня'
$dn = $iwT.GetMethod('DemoWifi', $sf).Invoke($null, @())
T 'демо: из сетей подключена одна' (@($dn | Where-Object { $_.Connected }).Count) 1
$dc = $iwT.GetMethod('DemoControl', $sf).Invoke($null, @())
T 'демо: Bluetooth — придуманные устройства' ($dc.Bt.Count) 2

# --- Прогулка по панели задач: только внизу экрана, видимая и во всю ширину
$tu = $iwT.GetMethod('TaskbarUsable', $sf); $rt = $asm.GetType('Kapsula.Native+RECT')
function RC([int]$l, [int]$t, [int]$r, [int]$b) { $o = [Activator]::CreateInstance($rt); $rt.GetField('L').SetValue($o, $l); $rt.GetField('T').SetValue($o, $t); $rt.GetField('R').SetValue($o, $r); $rt.GetField('B').SetValue($o, $b); ,$o }
$mon = RC 0 0 1920 1080
T 'панель задач: внизу — гуляет' ($tu.Invoke($null, @((RC 0 1032 1920 1080), $mon))) $true
T 'панель задач: спрятана — нет' ($tu.Invoke($null, @((RC 0 1078 1920 1126), $mon))) $false
T 'панель задач: сверху — нет' ($tu.Invoke($null, @((RC 0 0 1920 48), $mon))) $false
T 'панель задач: сбоку — нет' ($tu.Invoke($null, @((RC 0 0 62 1080), $mon))) $false

# --- зверёк несёт к карточке то, что на ней (и попутчик, и тот, что прыгает с окна)
$cm = $iwT.GetMethod('CarryMood', $sf)
T 'карточка: обычная — с письмом' ($cm.Invoke($null, @(''))) 'post'
T 'карточка: напоминание — с колокольчиком' ($cm.Invoke($null, @('bell'))) 'bell'
T 'карточка: звонок — с трубкой' ($cm.Invoke($null, @('phone'))) 'phone'
T 'карточка: достижение — с кубком' ($cm.Invoke($null, @('cup'))) 'cup'

# --- Ночной колпак: ночью — на свободной голове, не поверх короны
$pvT = $asm.GetType('Kapsula.PetView'); $oc = $pvT.GetMethod('OutfitCells', $sf)
$pvT.GetField('TestNight').SetValue($null, 1)
T 'колпак: ночью с бабочкой — колпак есть, повязка — без него' (($oc.Invoke($null, @('band'))).Length -eq 3 -and ($oc.Invoke($null, @('bow'))).Length -gt 6) $true
T 'колпак: корона остаётся короной' (($oc.Invoke($null, @('crown'))).Length) 5
T 'колпак: «без наряда» — без колпака' (($oc.Invoke($null, @('none'))).Length) 0
$pvT.GetField('TestNight').SetValue($null, 0)
T 'колпак: днём бабочка без колпака' (($oc.Invoke($null, @('bow'))).Length) 6
$pvT.GetField('TestNight').SetValue($null, -1)

# --- стикер: кадры GIF собираются по правилам самого GIF (холст во весь GIF, стирание и «верни как было»), битый файл — ошибка, а не пустой стикер
$ds = $iwT.GetMethod('DecodeSticker', $sf)
function GifLzw([int[]]$pix) { $codes = @(); foreach ($p in $pix) { $codes += 4, $p }; $codes += 5; $b = New-Object System.Collections.Generic.List[byte]; $acc = 0; $n = 0; foreach ($c in $codes) { $acc = $acc -bor ($c -shl $n); $n += 3; while ($n -ge 8) { $b.Add([byte]($acc -band 0xFF)); $acc = $acc -shr 8; $n -= 8 } }; if ($n -gt 0) { $b.Add([byte]($acc -band 0xFF)) }; ,([byte[]](@(2, $b.Count) + $b.ToArray() + @(0))) }
function GifFrame([int]$disp, [int]$left, [int]$idx) { ,([byte[]](@(0x21, 0xF9, 4, (($disp -shl 2) -bor 1), 10, 0, 0, 0, 0x2C, $left, 0, 0, 0, 2, 0, 2, 0, 0) + (GifLzw @($idx, $idx, $idx, $idx)))) }
function GifOf([object[]]$frames) { ,([byte[]]([Text.Encoding]::ASCII.GetBytes('GIF89a') + @(4, 0, 2, 0, 0x91, 0, 0, 0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255) + ($frames | ForEach-Object { $_ }) + @(0x3B))) }
function GifPx($bmp, [int]$x) { $p = New-Object byte[] 4; $bmp.CopyPixels((New-Object System.Windows.Int32Rect $x, 0, 1, 1), $p, 4, 0); '{0:X2}{1:X2}{2:X2}{3:X2}' -f $p[3], $p[2], $p[1], $p[0] }
$ga = [object[]]@((GifOf @((GifFrame 2 0 1), (GifFrame 1 2 3))), $null, $null); [void]$ds.Invoke($null, $ga)
T 'стикер: холст GIF — во весь его экран, а не по первому кадру' ('{0}x{1}' -f $ga[1][0].PixelWidth, $ga[1][0].PixelHeight) '4x2'
T 'стикер: место прошлого кадра стёрто (2) — без следов' ((GifPx $ga[1][1] 0) + ' ' + (GifPx $ga[1][1] 3)) '00000000 FF0000FF'
$ga = [object[]]@((GifOf @((GifFrame 1 0 1), (GifFrame 3 0 3), (GifFrame 1 2 2))), $null, $null); [void]$ds.Invoke($null, $ga)
T 'стикер: «верни как было» (3)' ((GifPx $ga[1][2] 0) + ' ' + (GifPx $ga[1][2] 3)) 'FFFF0000 FF00FF00'
$gb = [object[]]@([byte[]](1, 2, 3, 4), $null, $null)
T 'стикер: битый файл не открывается' $(try { [void]$ds.Invoke($null, $gb); 'открылся' } catch { 'ошибка' }) 'ошибка'

# --- Порты Kapsula на этом компьютере не пересекаются (в 0.6.1–0.6.3 пульт и звонки Discord делили 42073)
$ports = @('DiscordBridge', 'SteamBridge', 'ClaudeBridge', 'DiscordVoiceServer', 'PhoneCam', 'Phone') | ForEach-Object { $asm.GetType('Kapsula.' + $_).GetField('Port').GetValue($null) }
T 'порты: у каждой связи свой' (($ports | Sort-Object -Unique).Count) 6
T 'порты: звонки Discord — 42073, как в плагине' ($asm.GetType('Kapsula.DiscordVoiceServer').GetField('Port').GetValue($null)) 42073

# --- Команды острова плагину в Discord: несколько сразу, кавычки в имени экрана не ломают JSON
$dvs = $asm.GetType('Kapsula.DiscordVoiceServer')
$dvs.GetMethod('Command').Invoke($null, @('mute')); $dvs.GetMethod('Command').Invoke($null, @('stream:window:1"2\3'))
$cmdJson = $dvs.GetMethod('TakeCommands', [Reflection.BindingFlags]'NonPublic,Static').Invoke($null, @())
T 'discord: команды острова — правильный JSON' ((($cmdJson | ConvertFrom-Json).commands) -join '|') 'mute|stream:window:1"2\3'
T 'discord: после отправки очередь пуста' ($dvs.GetMethod('TakeCommands', [Reflection.BindingFlags]'NonPublic,Static').Invoke($null, @())) '{"commands":[]}'

# --- наряды за привычки: у каждого наряда есть название
T 'наряды: названий столько же, сколько нарядов' ($iwT.GetField('OutfitNames').GetValue($null).Length) ($iwT.GetField('OutfitIds').GetValue($null).Length)

# --- полученные наряды остаются насовсем: список через запятую
$oh = $iwT.GetMethod('OwnedHas', $sf)
T 'наряды: полученный — в списке' ($oh.Invoke($null, @('band,crown', 'crown'))) $true
T 'наряды: не полученный — нет' ($oh.Invoke($null, @('band,crown', 'bow'))) $false
T 'наряды: список пуст' ($oh.Invoke($null, @('', 'band'))) $false

# --- строка команд: ярлыки удаления программ — не программы; одна-две буквы ищутся с начала слова
$na = $iwT.GetMethod('NotApp')
T 'программы: «Деинсталлировать …» — не программа' ($na.Invoke($null, @(,'Деинсталлировать Foo'))) $true
T 'программы: «Uninstall Foo» — не программа' ($na.Invoke($null, @(,'Uninstall Foo'))) $true
T 'программы: «Удалить Foo» — не программа' ($na.Invoke($null, @(,'Удалить Foo'))) $true
T 'программы: «Удалённый помощник» — программа' ($na.Invoke($null, @(,'Удалённый помощник Windows'))) $false
T 'программы: обычная программа' ($na.Invoke($null, @(,'Блокнот'))) $false
$ws = $iwT.GetMethod('WordStart')
T 'поиск: «а» — начало второго слова' ($ws.Invoke($null, @('microsoft аудио', 'а'))) $true
T 'поиск: «а» посреди слова — мимо' ($ws.Invoke($null, @('деинсталлировать', 'а'))) $false
T 'поиск: после дефиса — начало слова' ($ws.Invoke($null, @('kapsula-демо', 'де'))) $true
T 'поиск: начало названия' ($ws.Invoke($null, @('блокнот', 'бл'))) $true

# --- «напомни …» в строке команд: когда сработает — словами
$rw = $iwT.GetMethod('RemindWhen')
T 'напомни: сегодня' ($rw.Invoke($null, @([DateTime]::Today.AddHours(15).AddMinutes(40), $false))) 'в 15:40'
T 'напомни: завтра' ($rw.Invoke($null, @([DateTime]::Today.AddDays(1).AddHours(9), $false))) 'завтра в 9:00'
T 'напомни: каждый день' ($rw.Invoke($null, @([DateTime]::Today.AddHours(23), $true))) 'каждый день в 23:00'
$far = [DateTime]::Today.AddDays(3).AddHours(9)
T 'напомни: дальше — с датой' ($rw.Invoke($null, @($far, $false))) ($far.ToString('d MMMM', [Globalization.CultureInfo]::GetCultureInfo('ru-RU')) + ' в 9:00')

# --- Библиотека программ (Library.cs): нечёткий поиск, раскладка, транслит, порядок, группы, «Часто», команда хаба
$libT = $asm.GetType('Kapsula.Lib'); $libItemT = $asm.GetType('Kapsula.LibItem')
$lm = $libT.GetMethod('Match', [type[]]@([string], [string]))
T 'библиотека: начало названия' (($lm.Invoke($null, @('Telegram', 'tele'))) -ge 900) $true
T 'библиотека: начало другого слова' ($lm.Invoke($null, @('Visual Studio Code', 'code'))) 786
T 'библиотека: подстрока внутри слова' (($lm.Invoke($null, @('OneNote', 'note'))) -ge 400 -and ($lm.Invoke($null, @('OneNote', 'note'))) -lt 600) $true
T 'библиотека: буквы по началам слов (vsc)' ($lm.Invoke($null, @('Visual Studio Code', 'vsc'))) 360
T 'библиотека: буквы с пропусками, но плотно (tlgrm)' (($lm.Invoke($null, @('Telegram', 'tlgrm'))) -ge 100 -and ($lm.Invoke($null, @('Telegram', 'tlgrm'))) -lt 200) $true
T 'библиотека: разбросанные буквы — мимо (тел → Терминал)' ($lm.Invoke($null, @('Терминал', 'тел'))) 0
T 'библиотека: одна буква посреди слова — мимо' ($lm.Invoke($null, @('Blender', 'e'))) 0
T 'библиотека: веса — начало > слово > подстрока > буквы' (($lm.Invoke($null, @('Code', 'co'))) -gt ($lm.Invoke($null, @('Visual Code', 'co'))) -and ($lm.Invoke($null, @('Visual Code', 'co'))) -gt ($lm.Invoke($null, @('Unicode', 'co'))) -and ($lm.Invoke($null, @('Unicode', 'cod'))) -gt ($lm.Invoke($null, @('Code Insiders Desktop', 'cid')))) $true
T 'библиотека: регистр не важен' ($lm.Invoke($null, @('TELEGRAM', 'teLEg'))) ($lm.Invoke($null, @('telegram', 'teleg')))
T 'библиотека: ё как е' (($lm.Invoke($null, @('Всё ещё', 'все ещ'))) -ge 900) $true
T 'библиотека: е находит ё' (($lm.Invoke($null, @('Тёмная тема', 'темн'))) -ge 900) $true
$lv = $libT.GetMethod('Variants')
T 'библиотека: раскладка — ntktuhfv → телеграм' (($lv.Invoke($null, @(,'ntktuhfv'))) -contains 'телеграм') $true
T 'библиотека: транслит — телеграм → telegram' (($lv.Invoke($null, @(,'телеграм'))) -contains 'telegram') $true
$libList = { param([object[]]$items) $l = [Activator]::CreateInstance([System.Collections.Generic.List``1].MakeGenericType($libItemT)); foreach ($i in $items) { $l.Add($i) }; ,$l }
$li = $libT.GetMethod('Item'); $ls = $libT.GetMethod('Search'); $ln = $libT.GetMethod('Names')
$apps = & $libList @($li.Invoke($null, @(0, 'Telegram', '')), $li.Invoke($null, @(0, 'Блокнот', '')), $li.Invoke($null, @(0, 'Visual Studio Code', '')), $li.Invoke($null, @(0, 'Телеграм Десктоп', '')))
T 'библиотека: «ntktuhfv» находит Telegram и Телеграм' ($ln.Invoke($null, @(,$ls.Invoke($null, @($apps, 'ntktuhfv', 24, 5))))) 'Telegram|Телеграм Десктоп'
T 'библиотека: «телеграм» находит Telegram' ($ln.Invoke($null, @(,$ls.Invoke($null, @($apps, 'телеграм', 24, 5))))) 'Телеграм Десктоп|Telegram'
T 'библиотека: «telegram» находит Телеграм' ($ln.Invoke($null, @(,$ls.Invoke($null, @($apps, 'telegram', 24, 5))))) 'Telegram|Телеграм Десктоп'
T 'библиотека: «,kjr» (раскладка) — Блокнот' ($ln.Invoke($null, @(,$ls.Invoke($null, @($apps, ',kjr', 24, 5))))) 'Блокнот'
T 'библиотека: пустой запрос — ничего' ($ln.Invoke($null, @(,$ls.Invoke($null, @($apps, '  ', 24, 5))))) ''
$mixed = & $libList @($li.Invoke($null, @(2, 'Звук: команда', 'звук')), $li.Invoke($null, @(1, 'Звук', 'звук|громкость')), $li.Invoke($null, @(0, 'Звукозапись', '')), $li.Invoke($null, @(0, 'Мой звук', '')))
T 'библиотека: порядок — программы, параметры, команды' ($ln.Invoke($null, @(,$ls.Invoke($null, @($mixed, 'звук', 24, 5))))) 'Звукозапись|Мой звук|Звук|Звук: команда'
T 'библиотека: программ — не больше заданного' ($ln.Invoke($null, @(,$ls.Invoke($null, @($mixed, 'звук', 1, 5))))) 'Звукозапись|Звук|Звук: команда'
$si = $libT.GetMethod('SettingItems').Invoke($null, @())
T 'библиотека: параметры — громкость → ms-settings:sound' (($ls.Invoke($null, @($si, 'громкость', 24, 5)))[0].Key) 'ms-settings:sound'
T 'библиотека: параметры — wifi по-английски' (($ls.Invoke($null, @($si, 'wifi', 24, 5)))[0].Key) 'ms-settings:network-wifi'
T 'библиотека: параметры — обои' (($ls.Invoke($null, @($si, 'обои', 24, 5)))[0].Key) 'ms-settings:personalization-background'
T 'библиотека: параметры — подпись «Параметры Windows»' ($si[0].Sub) 'Параметры Windows'
$cmdKeys = @(); foreach ($c in $libT.GetField('IslandCmds').GetValue($null)) { $cmdKeys += $c.Id }
T 'библиотека: команды строки острова — одна таблица' ($cmdKeys -join ',') 'camera,lock,theme,settings,light,chat,dictate,qr,record,snip,color'
$lg = $libT.GetMethod('Group')
foreach ($c in @(@('Telegram', '', '', '', 'Общение'), @('Steam', '', '', '', 'Игры'), @('Rockstar Games Launcher', '', '', '', 'Игры'), @('Visual Studio Code', 'C:\x\Code.exe', '', '', 'Разработка'), @('Git Bash', '', '', 'Git', 'Разработка'),
    @('Blender 4.2', '', '', 'Blender Foundation', 'Творчество'), @('Блокнот', '', '', '', 'Утилиты'), @('Калькулятор', '', 'Microsoft.WindowsCalculator_8wekyb3d8bbwe!App', '', 'Утилиты'),
    @('Firefox', '', '', '', 'Другое'), @('EarTrumpet', '', '', '', 'Другое'), @('Что-то', '', '', 'Steam', 'Игры'), @('Средство X', '', '', 'Средства разработки', 'Разработка'))) {
    T "библиотека: группа «$($c[0])»" ($lg.Invoke($null, @($c[0], $c[1], $c[2], $c[3]))) $c[4]
}
$hw = $libT.GetMethod('HasWord')
T 'библиотека: слово целиком — «ea» не находит EarTrumpet' ($hw.Invoke($null, @('eartrumpet', 'ea'))) $false
T 'библиотека: слово целиком — «ea app»' ($hw.Invoke($null, @('ea app', 'ea'))) $true
T 'библиотека: начало слова со звёздочкой' ($hw.Invoke($null, @('средства разработки', 'разработ*'))) $true
$gt = $libT.GetMethod('GroupsText')
T 'библиотека: группы по порядку, внутри — по имени, пустых нет' ($gt.Invoke($null, @(,(& $libList @($li.Invoke($null, @(0, 'Steam', '')), $li.Invoke($null, @(0, 'Блокнот', '')), $li.Invoke($null, @(0, 'Discord', '')), $li.Invoke($null, @(0, 'Minecraft', '')), $li.Invoke($null, @(0, 'Firefox', ''))))))) 'Общение:Discord;Игры:Minecraft,Steam;Утилиты:Блокнот;Другое:Firefox'
$pr = $libT.GetMethod('ParseRuns'); $fr = $libT.GetMethod('FormatRuns'); $fq = $libT.GetMethod('Frequent')
$runs = $pr.Invoke($null, @(,'0:Steam*2|0:Блокнот*5|битое|0:Discord*x|0:Firefox*0'))
T 'библиотека: счётчики — битые пропускаются' ($fr.Invoke($null, @(,$runs))) '0:Блокнот*5|0:Steam*2'
$five = & $libList @($li.Invoke($null, @(0, 'Steam', '')), $li.Invoke($null, @(0, 'Блокнот', '')), $li.Invoke($null, @(0, 'Discord', '')))
T 'библиотека: «Часто» — по числу запусков' ($ln.Invoke($null, @(,$fq.Invoke($null, @($five, $runs, 8))))) 'Блокнот|Steam'
T 'библиотека: «Часто» — не больше заданного' ($ln.Invoke($null, @(,$fq.Invoke($null, @($five, $runs, 1))))) 'Блокнот'
T 'библиотека: «Часто» — пока запусков нет, ряда нет' ($fq.Invoke($null, @($five, $pr.Invoke($null, @(,'')), 8))).Count 0
$sk = $libT.GetMethod('SkipShortcut')
foreach ($c in @(@('Uninstall Foo', 'C:\f\unins000.exe', $true), @('Справка Foo', 'C:\f\foo.exe', $true), @('Foo Website', '', $true), @('Foo', 'C:\f\readme.txt', $true), @('Foo', 'C:\f\help.chm', $true), @('Foo', 'C:\f\x.url', $true), @('EA Updater', 'C:\f\u.exe', $true), @('Foo', 'C:\f\foo.exe', $false), @('Удалённый помощник', '', $false))) {
    T "библиотека: ярлык «$($c[0])» → $($c[1])" ($sk.Invoke($null, @($c[0], $c[1]))) $c[2]
}
$ak = $libT.GetMethod('AppKey')
T 'библиотека: ключ ярлыка — по цели' ($ak.Invoke($null, @('C:\Start\Foo.lnk', 'C:\Foo\Foo.EXE', $null))) 'lnk:c:\foo\foo.exe'
T 'библиотека: ключ программы магазина — AUMID' ($ak.Invoke($null, @($null, $null, 'Microsoft.WindowsCalculator_8wekyb3d8bbwe!App'))) 'app:microsoft.windowscalculator_8wekyb3d8bbwe!app'
T 'библиотека: имя значка на диске — одно и то же' ($libT.GetMethod('IconFile').Invoke($null, @(,'lnk:c:\foo.exe'))) ($libT.GetMethod('IconFile').Invoke($null, @(,'lnk:c:\foo.exe')))
$tl = $libT.GetMethod('ToLine'); $fl = $libT.GetMethod('FromLine')
$back = $fl.Invoke($null, @(,$tl.Invoke($null, @(,$li.Invoke($null, @(0, 'Steam', '')))))); T 'библиотека: строка списка на диске туда и обратно' ($back.Name + '|' + $back.Key) 'Steam|0:Steam'
T 'библиотека: битая строка списка — пропуск' ($null -eq $fl.Invoke($null, @(,'только\tдва'))) $true
$ps = $libT.GetMethod('PanelSize')
T 'библиотека: панель на 1920×1040 — 680×520 (шире не вмещает окно острова)' (& { $s = $ps.Invoke($null, @([double]1920, [double]1040, [double]1, [double]680, [double]680)); "$($s.Width);$($s.Height)" }) '680;520'
T 'библиотека: маленький экран — не меньше 560×400' (& { $s = $ps.Invoke($null, @([double]800, [double]500, [double]1, [double]680, [double]680)); "$($s.Width);$($s.Height)" }) '560;400'
T 'библиотека: крупный остров (1,25) на 1366×728 — по 60 % и 70 %' (& { $s = $ps.Invoke($null, @([double]1366, [double]728, [double]1.25, [double]680, [double]680)); "$($s.Width);$($s.Height)" }) '655;407'
$qa = $libT.GetMethod('QueryArg')
foreach ($c in @(@($null, $true, ''), @('  тел ', $true, 'тел'), @("a`nb", $true, 'a b'), @(('я' * 150), $true, ('я' * 100)), @(42, $false, ''), @($true, $false, ''))) {
    $r = Call 'Lib' 'QueryArg' @($c[0], $null)
    T "библиотека: аргумент query «$($c[0])»" ("" + $r.Result + '|' + $r.Args[1]) ("" + $c[1] + '|' + $c[2])
}
T 'библиотека: имя команды хаба' ($asm.GetType('Kapsula.CoreHub').GetField('LibraryToggle').GetValue($null)) 'library.toggle'
# движение остров ⇄ библиотека: кривая Fluent, пружины без перелёта, длительности, слои, решение по library.toggle
$fe = $libT.GetMethod('FluentEase'); $cw = $libT.GetMethod('CritW'); $cr = $libT.GetMethod('CritRemain'); $nov = $libT.GetMethod('NoOvershootV')
T 'библиотека: кривая Fluent — от 0 до 1' ("" + $fe.Invoke($null, @([double]0)) + ';' + $fe.Invoke($null, @([double]1)) + ';' + $fe.Invoke($null, @([double]-1)) + ';' + $fe.Invoke($null, @([double]2))) '0;1;0;1'
T 'библиотека: кривая Fluent — середина уже почти у цели (0,89)' ([Math]::Round($fe.Invoke($null, @([double]0.5)), 2)) 0.89
$mono = $true; $prev = 0.0; for ($i = 1; $i -le 100; $i++) { $y = $fe.Invoke($null, @([double]($i / 100))); if ($y -lt $prev -or $y -gt 1) { $mono = $false }; $prev = $y }
T 'библиотека: кривая Fluent — без перелёта и возврата' $mono $true
$wo = $cw.Invoke($null, @([double]$libT.GetField('OpenMs').GetValue($null))); $wc = $cw.Invoke($null, @([double]$libT.GetField('CloseMs').GetValue($null)))
T 'библиотека: открытие 300 мс, закрытие 200 мс' ("" + $libT.GetField('OpenMs').GetValue($null) + ';' + $libT.GetField('CloseMs').GetValue($null)) '300;200'
T 'библиотека: к концу открытия пройдено 98 % пути' ([Math]::Round($cr.Invoke($null, @($wo, [double]0.3)), 3)) 0.02
T 'библиотека: к концу закрытия пройдено 98 % пути' ([Math]::Round($cr.Invoke($null, @($wc, [double]0.2)), 3)) 0.02
T 'библиотека: 95 % пути открытия — в пределах 167–333 мс' (& { $t = 0.0; while ($cr.Invoke($null, @($wo, [double]$t)) -gt 0.05) { $t += 0.001 }; $t -ge 0.167 -and $t -le 0.333 }) $true
T 'библиотека: 95 % пути закрытия — быстрее открытия, 150–200 мс' (& { $t = 0.0; while ($cr.Invoke($null, @($wc, [double]$t)) -gt 0.05) { $t += 0.001 }; $t -ge 0.150 -and $t -le 0.200 }) $true
# пружина с критическим затуханием, прерванная на полпути: из текущего места и скорости, без перелёта (шаг как у Spring)
$spT = $asm.GetType('Kapsula.Spring')
function SpringRun($x, $v, $target, $w) {
    $sp = [Activator]::CreateInstance($spT, @([double]$x, [double]($w * $w), [double](2 * $w)))
    $spT.GetField('Target').SetValue($sp, [double]$target)
    $spT.GetField('V').SetValue($sp, [double]$nov.Invoke($null, @([double]$x, [double]$target, [double]$v, [double]$w)))
    $over = 0.0; $steps = 0
    while ($spT.GetMethod('Step').Invoke($sp, @([double](1 / 60))) -and $steps -lt 600) {
        $steps++; $X = $spT.GetField('X').GetValue($sp)
        $o = if ($target -ge $x) { $X - $target } else { $target - $X }
        if ($o -gt $over) { $over = $o }
    }
    return @{ Over = $over; Ms = $steps * 1000 / 60 }
}
$r = SpringRun 220 0 680 $wo;    T 'библиотека: форма открывается без перелёта' ($r.Over -lt 0.05) $true
$r = SpringRun 680 0 220 $wc;    T 'библиотека: форма закрывается без перелёта' ($r.Over -lt 0.05) $true
$r = SpringRun 400 4000 220 $wc; T 'библиотека: закрытие посреди открытия — назад без перелёта' ($r.Over -lt 0.05) $true
$r = SpringRun 400 -9000 220 $wc; T 'библиотека: слишком быстрый разгон к цели срезается — без перелёта' ($r.Over -lt 0.05) $true
T 'библиотека: скорость, что перелетела бы цель, срезана до предельной' ($nov.Invoke($null, @([double]400, [double]220, [double]-9000, [double]10))) -1800
T 'библиотека: скорость от цели не трогается' ($nov.Invoke($null, @([double]400, [double]220, [double]500, [double]10))) 500
$lf = $libT.GetMethod('LayerFade')
T 'библиотека: слой виден только на последних 40 % пути' ("" + $lf.Invoke($null, @([double]0.5)) + ';' + $lf.Invoke($null, @([double]0.6)) + ';' + $lf.Invoke($null, @([double]0.8)) + ';' + $lf.Invoke($null, @([double]1))) '0;0;0.5;1'
$cs = $libT.GetMethod('ContentScale')
T 'библиотека: содержимое по ширине формы, от 0,75 до 1' ("" + $cs.Invoke($null, @([double]340, [double]680)) + ';' + $cs.Invoke($null, @([double]612, [double]680)) + ';' + $cs.Invoke($null, @([double]700, [double]680))) '0.75;0.9;1'
$ts = $libT.GetMethod('TailSnap')
T 'библиотека: хвост формы встаёт на место, а не тянется' ("" + $ts.Invoke($null, @([double]679, [double]680, [double]20)) + ';' + $ts.Invoke($null, @([double]676, [double]680, [double]20)) + ';' + $ts.Invoke($null, @([double]679, [double]680, [double]300)) + ';' + $ts.Invoke($null, @([double]680, [double]680, [double]0))) 'True;False;False;False'
$ta = $libT.GetMethod('ToggleAction')
foreach ($c in @(@($false, -1, -1, 1, 'закрыта — открыть'), @($true, -1, -1, 2, 'открыта — закрыть'), @($true, 40, -1, 0, 'дубль через 40 мс — дребезг'),
    @($false, 40, -1, 0, 'дубль закрытия через 40 мс — дребезг'), @($true, 120, -1, 2, 'через 120 мс снова — закрыть (прерывание)'), @($false, 120, -1, 1, 'через 120 мс после закрытия — открыть снова'),
    @($false, -1, 100, 0, 'щелчок по кнопке dock.txt закрыл, следом команда — не открывать'), @($false, 2000, 400, 1, 'щелчок мимо давно — открыть'))) {
    T "библиотека: library.toggle — $($c[4])" ($ta.Invoke($null, @([bool]$c[0], [int]$c[1], [int]$c[2]))) $c[3]
}
$cod = $libT.GetMethod('CloseOnDeactivate')
T 'библиотека: уход фокуса сразу после открытия — не закрывать' ("" + $cod.Invoke($null, @([int]50)) + ';' + $cod.Invoke($null, @([int]600)) + ';' + $cod.Invoke($null, @([int]-1))) 'False;True;True'
$since = $libT.GetMethod('Since')
T 'библиотека: прошло мс — отметки нет, обычно и через переполнение счётчика' ("" + $since.Invoke($null, @([int]0, [int]500)) + ';' + $since.Invoke($null, @([int]101, [int]500)) + ';' + $since.Invoke($null, @([int]2147483601, [int]-2147483646))) '-1;399;49'
# закрепление, «Недавние», разделы, игры и ярлыки
$lpk = $libT.GetMethod('ParseKeys'); $lfk = $libT.GetMethod('FormatKeys'); $ltp = $libT.GetMethod('TogglePin'); $lbk = $libT.GetMethod('ByKeys'); $pr2 = $libT.GetMethod('PushRecent'); $wo2 = $libT.GetMethod('Without')
T 'библиотека: закрепы — разбор без повторов и пустых' ($lfk.Invoke($null, @(,$lpk.Invoke($null, @(,'0:Steam||0:Блокнот|0:Steam| '))))) '0:Steam|0:Блокнот'
$pins = $lpk.Invoke($null, @(,'0:Steam'))
$pins = $ltp.Invoke($null, @($pins, '0:Discord')); $pins = $ltp.Invoke($null, @($pins, '0:Блокнот'))
T 'библиотека: закрепы — в порядке закрепления' ($lfk.Invoke($null, @(,$pins))) '0:Steam|0:Discord|0:Блокнот'
T 'библиотека: закрепы — повторное закрепление открепляет' ($lfk.Invoke($null, @(,$ltp.Invoke($null, @($pins, '0:Discord'))))) '0:Steam|0:Блокнот'
T 'библиотека: закрепы — ключ с «|» не записывается' ($lfk.Invoke($null, @(,([string[]]@('a', 'b|c', 'a', 'd'))))) 'a|d'
$papps = & $libList @($li.Invoke($null, @(0, 'Steam', '')), $li.Invoke($null, @(0, 'Блокнот', '')), $li.Invoke($null, @(0, 'Discord', '')), $li.Invoke($null, @(0, 'Firefox', '')))
$pins2 = $lpk.Invoke($null, @(,'0:Discord|0:Пропавшая|0:Steam'))
T 'библиотека: закреплённые по порядку, пропавшая программа тихо не показывается' ($ln.Invoke($null, @(,$lbk.Invoke($null, @($papps, $pins2, [int]::MaxValue, $null))))) 'Discord|Steam'
T 'библиотека: пропавшая программа из закрепов не удаляется' ($lfk.Invoke($null, @(,$pins2))) '0:Discord|0:Пропавшая|0:Steam'
$pinSet = [System.Collections.Generic.HashSet[string]]::new(); [void]$pinSet.Add('0:Discord'); [void]$pinSet.Add('0:Steam')
T 'библиотека: закреплённые не повторяются в группах' ($gt.Invoke($null, @(,$wo2.Invoke($null, @($papps, $pinSet))))) 'Утилиты:Блокнот;Другое:Firefox'
$lrec = $lpk.Invoke($null, @(,'0:Steam|0:Блокнот'))
$lrec = $pr2.Invoke($null, @($lrec, '0:Firefox')); $lrec = $pr2.Invoke($null, @($lrec, '0:Steam'))
T 'библиотека: «Недавние» — последний запуск первым, без повторов' ($lfk.Invoke($null, @(,$lrec))) '0:Steam|0:Firefox|0:Блокнот'
$many = [string[]]@(); for ($i = 0; $i -lt 30; $i++) { $many = $pr2.Invoke($null, @($many, "k$i")) }
T 'библиотека: «Недавние» — хранятся 20 последних' ("" + $many.Count + ';' + $many[0] + ';' + $many[19]) '20;k29;k10'
T 'библиотека: «Недавние» — до 8, без закреплённых' ($ln.Invoke($null, @(,$lbk.Invoke($null, @($papps, $lrec, [int]8, $pinSet))))) 'Firefox|Блокнот'
T 'библиотека: «Недавние» — не больше заданного' ($ln.Invoke($null, @(,$lbk.Invoke($null, @($papps, $lrec, [int]1, $null))))) 'Steam'
$lns = $libT.GetMethod('NextSection')
$secs = [System.Collections.Generic.List[int]]::new(); foreach ($x in 0, 4, 9) { $secs.Add($x) }
T 'библиотека: Tab — к следующему разделу и по кругу' ("" + $lns.Invoke($null, @($secs, 0, $false, 12)) + ';' + $lns.Invoke($null, @($secs, 6, $false, 12)) + ';' + $lns.Invoke($null, @($secs, 10, $false, 12))) '4;9;0'
T 'библиотека: Shift+Tab — к началу раздела, от него — к предыдущему' ("" + $lns.Invoke($null, @($secs, 6, $true, 12)) + ';' + $lns.Invoke($null, @($secs, 4, $true, 12)) + ';' + $lns.Invoke($null, @($secs, 0, $true, 12))) '4;0;9'
$lws = $libT.GetMethod('WheelStep')
T 'библиотека: колёсико — доезжает без перелёта' (& { $p = 0.0; $over = $false; for ($i = 0; $i -lt 60; $i++) { $p = $lws.Invoke($null, @($p, [double]300, [double](1 / 60))); if ($p -gt 300) { $over = $true } }; "$over;$p" }) 'False;300'
T 'библиотека: колёсико — 95 % пути за 200 мс' (& { $p = 0.0; for ($i = 0; $i -lt 12; $i++) { $p = $lws.Invoke($null, @($p, [double]100, [double](1 / 60))) }; $p -ge 94 -and $p -le 96 }) $true
# порядок поиска: поровну по весу — чаще запускаемое выше
$a1 = $li.Invoke($null, @(0, 'Steam Деки', '')); $a2 = $li.Invoke($null, @(0, 'Steam Лыжи', '')); $a2.Runs = 5
T 'библиотека: равный вес — выше то, что чаще запускали' ($ln.Invoke($null, @(,$ls.Invoke($null, @((& $libList @($a1, $a2)), 'steam', 24, 5))))) 'Steam Лыжи|Steam Деки'
$lsr = $libT.GetMethod('SteamRunId')
foreach ($c in @(@('steam://rungameid/570', '', '570'), @('C:\Steam\steam.exe', 'steam://rungameid/730', '730'), @('C:\Steam\steam.exe', '-applaunch 440 -novid', '440'), @('C:\Other\other.exe', '-applaunch 440', ''), @('C:\Foo\foo.exe', '', ''), @('steam://run/105600', '', '105600'))) {
    T "библиотека: игра Steam в ярлыке «$($c[0]) $($c[1])»" ($lsr.Invoke($null, @($c[0], $c[1]))) $c[2]
}
$lil = $libT.GetMethod('IconLocPath')
T 'библиотека: IconLocation «,0» — пусто' ($lil.Invoke($null, @(,',0'))) ''
T 'библиотека: IconLocation с номером' ($lil.Invoke($null, @(,'C:\Foo\foo.ico,3'))) 'C:\Foo\foo.ico'
T 'библиотека: IconLocation с переменной' ($lil.Invoke($null, @(,'%SystemRoot%\system32\shell32.dll,-25'))) ([Environment]::ExpandEnvironmentVariables('%SystemRoot%\system32\shell32.dll'))
# ярлык на переехавшую программу: Squirrel (app-x.y.z) и папки версий — на временных папках
$lmt = $libT.GetMethod('MovedTarget')
$tmpM = Join-Path ([IO.Path]::GetTempPath()) ('kapsula-moved-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force (Join-Path $tmpM 'FACEIT\app-2.7.0'), (Join-Path $tmpM 'FACEIT\app-2.8.0'), (Join-Path $tmpM 'Blox\Versions\version-new') | Out-Null
'a' | Set-Content (Join-Path $tmpM 'FACEIT\app-2.7.0\FACEIT.exe'); 'b' | Set-Content (Join-Path $tmpM 'FACEIT\app-2.8.0\FACEIT.exe'); 'c' | Set-Content (Join-Path $tmpM 'Blox\Versions\version-new\Player.exe')
(Get-Item (Join-Path $tmpM 'FACEIT\app-2.7.0\FACEIT.exe')).LastWriteTimeUtc = (Get-Date).ToUniversalTime().AddDays(-30)
T 'библиотека: Squirrel — свежая папка app-*' ($lmt.Invoke($null, @(,[string](Join-Path $tmpM 'FACEIT\FACEIT.exe')))) (Join-Path $tmpM 'FACEIT\app-2.8.0\FACEIT.exe')
T 'библиотека: папка версий — соседняя версия' ($lmt.Invoke($null, @(,[string](Join-Path $tmpM 'Blox\Versions\version-old\Player.exe')))) (Join-Path $tmpM 'Blox\Versions\version-new\Player.exe')
T 'библиотека: файл на месте — он сам' ($lmt.Invoke($null, @(,[string](Join-Path $tmpM 'Blox\Versions\version-new\Player.exe')))) (Join-Path $tmpM 'Blox\Versions\version-new\Player.exe')
T 'библиотека: не нашлось — пусто' ($lmt.Invoke($null, @(,[string](Join-Path $tmpM 'Nope\nope.exe')))) ''
Remove-Item -Recurse -Force $tmpM
$lge = $libT.GetMethod('GameExe')
$lgf = [System.Collections.Generic.List[System.Collections.Generic.KeyValuePair[string,long]]]::new()
foreach ($x in @(@('D:\G\unins000.exe', 900), @('D:\G\UnityCrashHandler64.exe', 800), @('D:\G\Hozy.exe', 10), @('D:\G\vc_redist.x64.exe', 700))) { $lgf.Add([System.Collections.Generic.KeyValuePair[string,long]]::new([string]$x[0], [long]$x[1])) }
T 'библиотека: exe игры — похожий названием, не установщик и не отчёт об ошибках' ($lge.Invoke($null, @($lgf, 'Hozy', 'Hozy'))) 'D:\G\Hozy.exe'
$gf2 = [System.Collections.Generic.List[System.Collections.Generic.KeyValuePair[string,long]]]::new()
foreach ($x in @(@('D:\G\a.exe', 10), @('D:\G\b.exe', 500), @('D:\G\setup.exe', 900))) { $gf2.Add([System.Collections.Generic.KeyValuePair[string,long]]::new([string]$x[0], [long]$x[1])) }
T 'библиотека: exe игры — иначе самый крупный' ($lge.Invoke($null, @($gf2, 'Тихая гавань', 'Quiet'))) 'D:\G\b.exe'
$gi = $li.Invoke($null, @(0, 'Visual Studio Code', '')); $gi.Group = 'Игры'
T 'библиотека: заданная группа (игры Steam) главнее названия' ($gt.Invoke($null, @(,(& $libList @($gi))))) 'Игры:Visual Studio Code'
$gi.Key = 'steam:570'; $back2 = $fl.Invoke($null, @(,$tl.Invoke($null, @(,$gi))))
T 'библиотека: группа игры переживает список на диске' ($back2.Group + '|' + $back2.Key) 'Игры|steam:570'
T 'библиотека: список прежней версии (6 полей) читается' ($fl.Invoke($null, @(,"k`tИмя`tp`tt`ta`tf"))).Group ''
$gi.Icon = 'D:\SteamLibrary\steamapps\common\Hozy\Hozy.exe'; $back3 = $fl.Invoke($null, @(,$tl.Invoke($null, @(,$gi))))
T 'библиотека: найденный exe игры переживает список на диске' $back3.Icon 'D:\SteamLibrary\steamapps\common\Hozy\Hozy.exe'
T 'библиотека: список прежней версии (7 полей) — exe ищется заново' ($fl.Invoke($null, @(,"k`tИмя`tp`tt`ta`tf`tИгры"))).Icon ''
# перечитывать ли список при открытии: не собирали, прошло 10 минут, поменялись папки «Пуска»; иначе — нет
$rso = $libT.GetMethod('RescanOnOpen')
function RSO($at, $now, $was, $is) { $rso.Invoke($null, @([int]$at, [int]$now, [long]$was, [long]$is)) }
T 'библиотека: при открытии — списка ещё не собирали' (RSO 0 5000 0 0) $true
T 'библиотека: при открытии — минуту назад, ярлыки те же — не перечитывать' (RSO 1001 61001 7 7) $false
T 'библиотека: при открытии — 10 минут назад — перечитать' (RSO 1001 601001 7 7) $true
T 'библиотека: при открытии — в «Пуске» поменялись ярлыки — перечитать' (RSO 1001 2001 7 8) $true
T 'библиотека: при открытии — через переполнение счётчика времени' ("" + (RSO 2147483001 -2147483000 7 7) + ';' + (RSO -2147483000 2147483001 7 7)) 'False;True'
# отпечаток папок «Пуска» (IslandWindow.DirStamp): ярлык в подпапке появился или пропал — отпечаток другой; на временной папке
$tmpDs = Join-Path ([IO.Path]::GetTempPath()) ('kapsula-stamp-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force (Join-Path $tmpDs 'Vendor\App') | Out-Null
foreach ($d in $tmpDs, (Join-Path $tmpDs 'Vendor'), (Join-Path $tmpDs 'Vendor\App')) { (Get-Item $d).LastWriteTimeUtc = [DateTime]::new(2026, 1, 1, 0, 0, 0, [DateTimeKind]::Utc) }
function DS { (Call 'IslandWindow' 'DirStamp' @([string]$tmpDs)).Result }
$ds0 = DS
T 'библиотека: отпечаток папок — ничего не менялось, тот же' (DS) $ds0
'x' | Set-Content (Join-Path $tmpDs 'Vendor\App\App.lnk')
$ds1 = DS
T 'библиотека: отпечаток папок — ярлык в подпапке появился' ($ds1 -ne $ds0) $true
New-Item -ItemType Directory -Force (Join-Path $tmpDs 'Vendor\Second') | Out-Null
T 'библиотека: отпечаток папок — новая подпапка' ((DS) -ne $ds1) $true
T 'библиотека: отпечаток папок — нет папки, не падает' ((Call 'IslandWindow' 'DirStamp' @([string](Join-Path $tmpDs 'нет такой'))).Result) 17
Remove-Item -Recurse -Force $tmpDs
# отпечаток мест со списком программ (IslandWindow.SourcesStamp): steamapps, манифесты Epic и папки программ магазина —
# без обхода вглубь. Новый appmanifest_*.acf меняет отпечаток, файл в папке самой игры — нет; на временной папке
$tmpSs = Join-Path ([IO.Path]::GetTempPath()) ('kapsula-sources-' + [Guid]::NewGuid().ToString('N'))
$ssApps = Join-Path $tmpSs 'steamapps'
New-Item -ItemType Directory -Force (Join-Path $ssApps 'common\Game') | Out-Null
foreach ($d in $ssApps, (Join-Path $ssApps 'common'), (Join-Path $ssApps 'common\Game')) { (Get-Item $d).LastWriteTimeUtc = [DateTime]::new(2026, 1, 1, 0, 0, 0, [DateTimeKind]::Utc) }
$ssM = $asm.GetType('Kapsula.IslandWindow').GetMethod('SourcesStamp')
function SS {
    $sa = New-Object object[] 2
    $sa[0] = [string[]]@(); $sa[1] = [string[]]@($ssApps, (Join-Path $tmpSs 'нет такой'))
    $ssM.Invoke($null, $sa)
}
$ss0 = SS
T 'библиотека: отпечаток мест — ничего не менялось, тот же' (SS) $ss0
'x' | Set-Content (Join-Path $ssApps 'common\Game\save.dat')
T 'библиотека: отпечаток мест — файл в папке игры не в счёт' (SS) $ss0
'x' | Set-Content (Join-Path $ssApps 'appmanifest_570.acf')
T 'библиотека: отпечаток мест — новая игра Steam (appmanifest)' ((SS) -ne $ss0) $true
T 'библиотека: время папки — нет папки, 0' ((Call 'IslandWindow' 'DirTime' @([string](Join-Path $tmpSs 'нет такой'))).Result) 0
Remove-Item -Recurse -Force $tmpSs
# --- Хаб dev.txt: что Kapsula рассказывает другим приложениям (CoreHub.cs) — музыка, погода, календарь, непрочитанное, нагрузка
Add-Type -AssemblyName System.Web.Extensions
$chT = $asm.GetType('Kapsula.CoreHub')
$hubJs = New-Object System.Web.Script.Serialization.JavaScriptSerializer
function HubJson($o) { if ($null -eq $o) { 'null' } else { $hubJs.Serialize($o) } }

# значок погоды: все коды, которые понимает сам остров (Weather.Describe), и незнакомые
$wi = $chT.GetMethod('WeatherIcon')
foreach ($c in @(@(0, 'clear'), @(1, 'clear'), @(2, 'cloudy'), @(3, 'cloudy'), @(45, 'fog'), @(48, 'fog'), @(51, 'rain'), @(57, 'rain'), @(61, 'rain'), @(67, 'rain'),
                 @(71, 'snow'), @(77, 'snow'), @(80, 'rain'), @(82, 'rain'), @(85, 'snow'), @(86, 'snow'), @(95, 'storm'), @(99, 'storm'), @(-1, 'cloudy'), @(42, 'cloudy'))) {
    T "хаб: значок погоды для кода $($c[0])" ($wi.Invoke($null, @([int]$c[0]))) $c[1]
}
$wdT = $asm.GetType('Kapsula.WeatherData')
$wd = [Activator]::CreateInstance($wdT)
$wdT.GetField('City').SetValue($wd, 'Киев'); $wdT.GetField('Temp').SetValue($wd, [double]-3.6); $wdT.GetField('Code').SetValue($wd, [int]71)
$ws2 = $chT.GetMethod('WeatherState')
T 'хаб: погода — градусы целые, подпись и значок' (HubJson $ws2.Invoke($null, @($true, $wd))) '{"temp":-4,"text":"Снег","icon":"snow","city":"Киев"}'
T 'хаб: погода — показывать запретили' (HubJson $ws2.Invoke($null, @($false, $wd))) 'null'
T 'хаб: погода — не загружена' (HubJson $ws2.Invoke($null, @($true, $null))) 'null'
$wdT.GetField('Error').SetValue($wd, 'нет связи')
T 'хаб: погода — вместо прогноза ошибка' (HubJson $ws2.Invoke($null, @($true, $wd))) 'null'

# музыка
$ms = $chT.GetMethod('MediaState')
T 'хаб: музыка — трек' (HubJson $ms.Invoke($null, @($true, $true, $false, 'Ночной маршрут', 'Kapsula Demo', 'Spotify', $null, [double]0, [double]0, [long]0))) '{"playing":false,"title":"Ночной маршрут","artist":"Kapsula Demo","app":"Spotify"}'
T 'хаб: музыка — трека нет' (HubJson $ms.Invoke($null, @($true, $false, $false, '', '', '', $null, [double]0, [double]0, [long]0))) 'null'
T 'хаб: музыка — показывать запретили' (HubJson $ms.Invoke($null, @($false, $true, $true, 'А', 'Б', 'В', 'data:image/jpeg;base64,AAAA', [double]215.4, [double]37.2, [long]1795300000000))) 'null'
# время: длина и позиция — до десятых, positionAt — целые миллисекунды; обложка — как есть
$mst = $ms.Invoke($null, @($true, $true, $true, 'А', 'Б', 'В', 'data:image/jpeg;base64,AAAA', [double]215.43, [double]37.18, [long]1795300000000))
T 'хаб: музыка — с длиной и обложкой' (HubJson $mst) '{"playing":true,"title":"А","artist":"Б","app":"В","cover":"data:image/jpeg;base64,AAAA","duration":215.4,"position":37.2,"positionAt":1795300000000}'
T 'хаб: музыка — типы времени' ("$($mst['duration'].GetType().Name) $($mst['position'].GetType().Name) $($mst['positionAt'].GetType().Name)") 'Double Double Int64'
T 'хаб: музыка — без длины времени нет' (HubJson $ms.Invoke($null, @($true, $true, $true, 'А', 'Б', 'В', $null, [double]-1, [double]5, [long]1795300000000))) '{"playing":true,"title":"А","artist":"Б","app":"В"}'
T 'хаб: музыка — позиция не дальше длины' (HubJson $ms.Invoke($null, @($true, $true, $true, 'А', '', '', '', [double]200, [double]203.7, [long]1))) '{"playing":true,"title":"А","artist":"","app":"","duration":200,"position":200,"positionAt":1}'
# альбом и цвет трека — необязательные; canSeek — всегда, последним полем; null так и остаётся null
$mm = $chT.GetMethod('MediaMore')
T 'хаб: музыка — альбом и цвет' (HubJson $mm.Invoke($null, @($ms.Invoke($null, @($true, $true, $true, 'А', 'Б', 'В', $null, [double]0, [double]0, [long]0)), 'Альбом', '#1a2b3c', $false))) '{"playing":true,"title":"А","artist":"Б","app":"В","album":"Альбом","color":"#1a2b3c","canSeek":false}'
T 'хаб: музыка — без альбома и цвета' (HubJson $mm.Invoke($null, @($ms.Invoke($null, @($true, $true, $true, 'А', 'Б', 'В', $null, [double]0, [double]0, [long]0)), '', $null, $false))) '{"playing":true,"title":"А","artist":"Б","app":"В","canSeek":false}'
T 'хаб: музыка — альбом при запрете не уходит' (HubJson $mm.Invoke($null, @($null, 'Альбом', '#1a2b3c', $true))) 'null'
T 'хаб: музыка — плеер умеет перематывать' (HubJson $mm.Invoke($null, @($ms.Invoke($null, @($true, $true, $true, 'А', 'Б', 'В', $null, [double]200, [double]10, [long]1)), 'Альбом', $null, $true))) '{"playing":true,"title":"А","artist":"Б","app":"В","duration":200,"position":10,"positionAt":1,"album":"Альбом","canSeek":true}'
T 'хаб: музыка — плеер не умеет перематывать' (HubJson $mm.Invoke($null, @($ms.Invoke($null, @($true, $true, $false, 'А', 'Б', 'В', $null, [double]200, [double]10, [long]1)), '', $null, $false))) '{"playing":false,"title":"А","artist":"Б","app":"В","duration":200,"position":10,"positionAt":1,"canSeek":false}'
# media.seek: position — секунды от начала трека; отрицательное — начало; не число — отказ
$sa = $chT.GetMethod('SeekArg')
function SeekArgOf($v) { $a = [object[]]@($v, $null); $ok = $sa.Invoke($null, $a); return "$ok $($a[1])" }
T 'хаб: перемотка — целое число' (SeekArgOf ([int]42)) 'True 42'
T 'хаб: перемотка — дробное число' (SeekArgOf ([double]12.5)) 'True 12.5'
T 'хаб: перемотка — decimal' (SeekArgOf ([decimal]7.25)) 'True 7.25'
T 'хаб: перемотка — меньше нуля — начало' (SeekArgOf ([double]-5)) 'True 0'
T 'хаб: перемотка — строка' (SeekArgOf '30') 'False 0'
T 'хаб: перемотка — null' (SeekArgOf $null) 'False 0'
T 'хаб: перемотка — NaN' (SeekArgOf ([double]::NaN)) 'False 0'
T 'хаб: перемотка — бесконечность' (SeekArgOf ([double]::PositiveInfinity)) 'False 0'
T 'хаб: цвет трека — #rrggbb' ($chT.GetMethod('Hex').Invoke($null, @([System.Windows.Media.Color]::FromRgb(10, 171, 255)))) '#0aabff'
T 'хаб: миллисекунды с 1970 года' ($chT.GetMethod('UnixMs').Invoke($null, @([datetime]::SpecifyKind([datetime]'2026-11-24 10:00:00.250', 'Utc')))) '1795514400250'

# маленькая обложка: вписана в 256×256 без искажений, JPEG; битая — null
$cdu = $chT.GetMethod('CoverDataUri')
function CoverPng($w, $h) {
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::FromArgb(200, 40, 90, 160)); $g.FillEllipse([System.Drawing.Brushes]::Orange, 0, 0, $w / 2, $h / 2); $g.Dispose()
    $mem = New-Object System.IO.MemoryStream; $bmp.Save($mem, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    return ,$mem.ToArray()
}
function CoverSize($uri) {
    $bytes = [Convert]::FromBase64String($uri.Substring('data:image/jpeg;base64,'.Length))
    $img = [System.Drawing.Image]::FromStream((New-Object System.IO.MemoryStream (,$bytes)))
    $s = "$($img.Width)x$($img.Height) $($img.RawFormat.Guid -eq [System.Drawing.Imaging.ImageFormat]::Jpeg.Guid)"; $img.Dispose(); return $s
}
$cu1 = $cdu.Invoke($null, @(,(CoverPng 600 600)))
T 'хаб: обложка — data-URI JPEG' ($cu1.StartsWith('data:image/jpeg;base64,')) $true
T 'хаб: обложка — квадрат в 256' (CoverSize $cu1) '256x256 True'
T 'хаб: обложка — влезает в 32 КБ' ($cu1.Length -le 32768) $true
T 'хаб: обложка — широкая без искажений' (CoverSize ($cdu.Invoke($null, @(,(CoverPng 640 360))))) '256x144 True'
T 'хаб: обложка — высокая без искажений' (CoverSize ($cdu.Invoke($null, @(,(CoverPng 301 997))))) '77x256 True'
T 'хаб: обложка — маленькая не растягивается' (CoverSize ($cdu.Invoke($null, @(,(CoverPng 40 40))))) '40x40 True'
T 'хаб: обложка — битая' ($null -eq $cdu.Invoke($null, @(,([byte[]](1..200))))) $true
T 'хаб: обложка — пустая' ($null -eq $cdu.Invoke($null, @(,([byte[]]@())))) $true

# якорь хода песни: новый — только когда получатель иначе показал бы неправду
$na = $chT.GetMethod('NewAnchor')
$t0 = [datetime]::SpecifyKind([datetime]'2026-11-24 10:00:00', 'Utc')
function Anchor($wasKey, $wasPlaying, $wasPos, $key, $playing, $pos, $sec, $dur) {
    if ($null -eq $dur) { $dur = 215.4 }
    $na.Invoke($null, @($wasKey, [bool]$wasPlaying, [double]215.4, [double]$wasPos, $t0, $key, [bool]$playing, [double]$dur, [double]$pos, $t0.AddSeconds($sec)))
}
T 'якорь: первый раз' (Anchor $null $true 0 'a' $true 10 0) $true
T 'якорь: играет ровно' (Anchor 'a' $true 30 'a' $true 40 10) $false
T 'якорь: дрожание вперёд на секунду' (Anchor 'a' $true 30 'a' $true 41 10) $false
T 'якорь: дрожание назад на секунду' (Anchor 'a' $true 30 'a' $true 39 10) $false
T 'якорь: перемотка вперёд' (Anchor 'a' $true 30 'a' $true 70 10) $true
T 'якорь: перемотка назад' (Anchor 'a' $true 30 'a' $true 5 10) $true
T 'якорь: пауза' (Anchor 'a' $true 30 'a' $false 40 10) $true
T 'якорь: на паузе стоит' (Anchor 'a' $false 40 'a' $false 40 60) $false
T 'якорь: продолжили' (Anchor 'a' $false 40 'a' $true 40 60) $true
T 'якорь: перемотка на паузе' (Anchor 'a' $false 40 'a' $false 120 60) $true
T 'якорь: другой трек' (Anchor 'a' $true 30 'b' $true 40 10) $true
T 'якорь: другая длина' (Anchor 'a' $true 30 'a' $true 40 10 180) $true
T 'якорь: у конца трека полоса стоит' (Anchor 'a' $true 210 'a' $true 215.4 60) $false

# текст песни: время строк — со сдвигом пользователя и до сотых, synced всегда true; нечего или нельзя показывать — null
$lsm = $chT.GetMethod('LyricsState')
$llT = $asm.GetType('Kapsula.LyricLine')
function LyrList($pairs) {
    $l = [Activator]::CreateInstance(([System.Collections.Generic.List`1]).MakeGenericType($llT))
    for ($i = 0; $i -lt $pairs.Count; $i += 2) {
        $x = [Activator]::CreateInstance($llT); $llT.GetField('T').SetValue($x, [double]$pairs[$i]); $llT.GetField('Text').SetValue($x, $pairs[$i + 1]); $l.Add($x)
    }
    return ,$l
}
function Lyr($share, $on, $has, $title, $artist, $lines, $off) { $lsm.Invoke($null, @([bool]$share, [bool]$on, [bool]$has, $title, $artist, $lines, [double]$off)) }
$ll3 = LyrList @(12.3, 'Город гаснет за стеклом', 15.678, '♪', 20, 'Ночь длинна')
T 'хаб: текст песни — три строки' (HubJson (Lyr $true $true $true 'Ночной маршрут' 'Kapsula Demo' $ll3 0)) '{"title":"Ночной маршрут","artist":"Kapsula Demo","synced":true,"lines":[{"t":12.3,"text":"Город гаснет за стеклом"},{"t":15.68,"text":"♪"},{"t":20,"text":"Ночь длинна"}]}'
T 'хаб: текст песни — сдвиг вперёд' (HubJson (Lyr $true $true $true 'А' 'Б' $ll3 0.5)) '{"title":"А","artist":"Б","synced":true,"lines":[{"t":11.8,"text":"Город гаснет за стеклом"},{"t":15.18,"text":"♪"},{"t":19.5,"text":"Ночь длинна"}]}'
T 'хаб: текст песни — сдвиг назад' (HubJson (Lyr $true $true $true 'А' '' (LyrList @(1.004, 'x', 2.996, '')) -1)) '{"title":"А","artist":"","synced":true,"lines":[{"t":2,"text":"x"},{"t":4,"text":"♪"}]}'
T 'хаб: текст песни — без «-0»' (HubJson (Lyr $true $true $true 'А' 'Б' (LyrList @(0.5, 'x')) 0.5)) '{"title":"А","artist":"Б","synced":true,"lines":[{"t":0,"text":"x"}]}'
T 'хаб: текст песни — делиться запретили' (HubJson (Lyr $false $true $true 'А' 'Б' $ll3 0)) 'null'
T 'хаб: текст песни — тексты выключены' (HubJson (Lyr $true $false $true 'А' 'Б' $ll3 0)) 'null'
T 'хаб: текст песни — текста нет' (HubJson (Lyr $true $true $false 'А' 'Б' $ll3 0)) 'null'
T 'хаб: текст песни — без строк' (HubJson (Lyr $true $true $true 'А' 'Б' $null 0)) 'null'
# не влезает в 48 КБ — строки отбрасываются с конца, начало и порядок те же
$pairs = New-Object System.Collections.ArrayList
for ($i = 0; $i -lt 3000; $i++) { [void]$pairs.Add($i * 1.5); [void]$pairs.Add("Очень длинная строка песни номер $i") }
$lbig = Lyr $true $true $true 'А' 'Б' (LyrList $pairs.ToArray()) 0
$lbigJson = HubJson $lbig
$lbigN = $lbig['lines'].Count
T 'хаб: текст песни — длинный влезает в 48 КБ' ([Text.Encoding]::UTF8.GetByteCount($lbigJson) -le 49152) $true
T 'хаб: текст песни — длинный обрезан почти впритык' ([Text.Encoding]::UTF8.GetByteCount($lbigJson) -gt 49152 - 120) $true
T 'хаб: текст песни — обрезан с конца' ("$($lbigN -gt 100 -and $lbigN -lt 3000) $($lbig['lines'][0]['text']) $($lbig['lines'][$lbigN - 1]['t'])") "True Очень длинная строка песни номер 0 $(($lbigN - 1) * 1.5)"

# календарь: сегодняшние события, которые ещё не кончились, по порядку, не больше пяти
$ceT = $asm.GetType('Kapsula.CalEvent')
$evList = [Activator]::CreateInstance(([System.Collections.Generic.List`1]).MakeGenericType($ceT))
function HubEv($title, $start, $end, $allDay) {
    $e = [Activator]::CreateInstance($ceT)
    $ceT.GetField('Subject').SetValue($e, $title); $ceT.GetField('Location').SetValue($e, 'тайное место'); $ceT.GetField('Start').SetValue($e, [datetime]$start)
    if ($end) { $ceT.GetField('End').SetValue($e, [datetime]$end) }
    $ceT.GetField('AllDay').SetValue($e, [bool]$allDay)
    $evList.Add($e)
}
HubEv 'Завтра' '2026-11-19 09:00' '2026-11-19 10:00' $false
HubEv 'Поздний' '2026-11-18 23:00' '2026-11-19 01:00' $false
HubEv 'В' '2026-11-18 17:00' '2026-11-18 18:00' $false
HubEv 'Б' '2026-11-18 16:00' '2026-11-18 17:00' $false
HubEv 'А' '2026-11-18 15:00' '2026-11-18 16:00' $false
HubEv 'Сейчас' '2026-11-18 14:00' $null $false
HubEv 'Минуту назад' '2026-11-18 13:59' $null $false
HubEv 'Идёт' '2026-11-18 13:30' '2026-11-18 14:30' $false
HubEv 'Кончилось' '2026-11-18 09:00' '2026-11-18 10:00' $false
HubEv 'Весь день' '2026-11-18 00:00' '2026-11-19 00:00' $true
HubEv 'Ночная смена' '2026-11-17 22:00' '2026-11-18 15:00' $false
HubEv 'Вчера' '2026-11-17 10:00' '2026-11-17 11:00' $false
HubEv 'Вчера весь день' '2026-11-17 00:00' '2026-11-18 00:00' $true
$te = $chT.GetMethod('TodayEvents')
$hubNow = [datetime]'2026-11-18 14:00'
$got = $te.Invoke($null, [object[]]@($evList, $hubNow))
T 'хаб: события — не больше пяти' $got.Length 5
T 'хаб: события — сегодняшние и не кончившиеся, по порядку' (($got | ForEach-Object { $_['title'] + ' ' + $_['start'] + '-' + $_['end'] }) -join '|') 'Ночная смена 00:00-15:00|Весь день 00:00-23:59|Идёт 13:30-14:30|Сейчас 14:00-14:00|А 15:00-16:00'
T 'хаб: события — только название и время' (($got[2].Keys | Sort-Object) -join ',') 'end,start,title'
T 'хаб: события — «весь день» помечен' (($got[1].Keys | Sort-Object) -join ',') 'allDay,end,start,title'
$got = $te.Invoke($null, [object[]]@($evList, [datetime]'2026-11-18 23:30'))
T 'хаб: события — поздним вечером остаётся то, что идёт' (($got | ForEach-Object { $_['title'] + ' ' + $_['start'] + '-' + $_['end'] }) -join '|') 'Весь день 00:00-23:59|Поздний 23:00-01:00'
$cs = $chT.GetMethod('CalendarState')
T 'хаб: календарь — событий нет, но доступ есть' (HubJson $cs.Invoke($null, [object[]]@($true, $true, $evList, [datetime]'2026-11-20 12:00'))) '{"events":[]}'
T 'хаб: календарь — доступа нет' (HubJson $cs.Invoke($null, [object[]]@($true, $false, $evList, $hubNow))) 'null'
T 'хаб: календарь — показывать запретили' (HubJson $cs.Invoke($null, [object[]]@($false, $true, $evList, $hubNow))) 'null'

# непрочитанное
$us = $chT.GetMethod('UnreadState')
T 'хаб: непрочитанное — сумма и по программам' (HubJson $us.Invoke($null, @($true, $true, 2, 3))) '{"total":5,"apps":{"discord":2,"steam":3}}'
T 'хаб: непрочитанное — ничего нет' (HubJson $us.Invoke($null, @($true, $true, 0, 0))) '{"total":0,"apps":{"discord":0,"steam":0}}'
T 'хаб: непрочитанное — показывать запретили' (HubJson $us.Invoke($null, @($false, $true, 2, 3))) 'null'
T 'хаб: непрочитанное — счётчик выключен в Kapsula' (HubJson $us.Invoke($null, @($true, $false, 2, 3))) 'null'

# нагрузка
$ss = $chT.GetMethod('SystemState')
T 'хаб: нагрузка — всё измерено' (HubJson $ss.Invoke($null, @([double]0.354, 48, 66, [double]1536.4, [double]200))) '{"cpu":35,"ram":48,"gpu":66,"down":1536,"up":200}'
T 'хаб: нагрузка — без видеокарты и пока без сети' (HubJson $ss.Invoke($null, @([double]1.2, 48, -1, [double]-1, [double]-1))) '{"cpu":100,"ram":48,"gpu":null}'
$ll = $chT.GetMethod('LoadLine')
T 'нагрузка в игре: строка' ($ll.Invoke($null, @([double]0.35, 66, 48))) 'ЦП 35% · ГП 66% · ОЗУ 48%'
T 'нагрузка в игре: без видеокарты' ($ll.Invoke($null, @([double]0.05, -1, 100))) 'ЦП 5% · ОЗУ 100%'
# видеокарта (Overlays.cs, IslandWindow.GpuSum): разница двух снимков «GPU Engine» по каждому движку, как в Диспетчере задач.
# Счётчик «Utilization Percentage» — время работы движка в 100 нс; за секунду (10 000 000) движок работал $busy
function GpuSnap([object[]]$engines) {
    $d = [System.Collections.Generic.Dictionary[string, System.Diagnostics.CounterSample]]::new()
    foreach ($e in $engines) { $d[$e[0]] = New-Object System.Diagnostics.CounterSample ([long]$e[1], [long]0, [long]10000000, [long]10000000, [long]0, [long]$e[2], ([System.Diagnostics.PerformanceCounterType]::Timer100Ns)) }
    ,$d
}
function GpuSum($prev, $cur) { (Call 'IslandWindow' 'GpuSum' @($prev, $cur)).Result }
$g0 = GpuSnap @(@('pid_1_eng_0_engtype_3D', 0, 0), @('pid_2_eng_0_engtype_3D', 0, 0), @('pid_3_eng_0_engtype_3D', 0, 0))
T 'видеокарта: два движка по 25 % за секунду — 50 %' (GpuSum $g0 (GpuSnap @(@('pid_1_eng_0_engtype_3D', 2500000, 10000000), @('pid_2_eng_0_engtype_3D', 2500000, 10000000)))) 50
T 'видеокарта: движок нового процесса (без пары в прошлом снимке) пропускается' (GpuSum $g0 (GpuSnap @(@('pid_1_eng_0_engtype_3D', 3000000, 10000000), @('pid_9_eng_0_engtype_3D', 9000000, 10000000)))) 30
T 'видеокарта: больше 100 % не бывает' (GpuSum $g0 (GpuSnap @(@('pid_1_eng_0_engtype_3D', 8000000, 10000000), @('pid_2_eng_0_engtype_3D', 8000000, 10000000)))) 100
T 'видеокарта: снимки без движков — 0' (GpuSum (GpuSnap @()) (GpuSnap @())) 0
# прошлый снимок годится для разницы, только если он свежий; иначе замер снимает два своих с короткой паузой (GpuPrevFresh)
function GPF($has, $since) { (Call 'IslandWindow' 'GpuPrevFresh' @([bool]$has, [int]$since)).Result }
T 'видеокарта: снимали две секунды назад — годится' (GPF 1 2000) $true
T 'видеокарта: первый замер — два снимка с паузой' (GPF 0 -1) $false
T 'видеокарта: прошлый снимок старше 5 секунд (открыли «Систему» после перерыва) — два снимка с паузой' (GPF 1 6000) $false
T 'видеокарта: отметки нет — два снимка с паузой' (GPF 1 -1) $false

# переключатели «Показывать…» (общий и два прежних) и строка «Нагрузка в игре» лежат в своих разделах окна настроек
$lay = $asm.GetType('Kapsula.SettingsWindow').GetField('Layout', $sf).GetValue($null)
$secOf = @{}; foreach ($l in $lay) { foreach ($t in $l) { $secOf[$t] = $l[0] } }
T 'настройки: «Делиться с приложениями dev.txt» — в «Приватности»' $secOf['Делиться с приложениями dev.txt'] 'Приватность'
T 'настройки: «Показывать музыку…» — в «Приватности»' $secOf['Показывать музыку, погоду и события другим приложениям dev.txt'] 'Приватность'
T 'настройки: «Показывать счётчик непрочитанного» — в «Приватности»' $secOf['Показывать счётчик непрочитанного'] 'Приватность'
T 'настройки: «Нагрузка в капсуле во время игры» — в «Играх»' $secOf['Нагрузка в капсуле во время игры'] 'Игры'
T 'настройки: «Предупреждать о дожде» — в «Уведомлениях»' $secOf['Предупреждать о дожде'] 'Уведомления'
T 'настройки: «Календарь по ссылке» — в «Уведомлениях», рядом с напоминаниями' $secOf['Календарь по ссылке'] 'Уведомления'
T 'настройки: «Проверка камеры» — в «Телефоне»' $secOf['Проверка камеры'] 'Телефон'

# --- Семья dev.txt (Family.cs, CoreHub.cs): «Не беспокоить», свой значок в трее, быстрые действия, клавиши, уведомления
# «Не беспокоить»: своё или общее из core.txt; время общего вышло, а выключение ещё не пришло, — уже не тихо
$qo = $chT.GetMethod('QuietOn')
$qn = [datetime]'2026-11-19 12:00'; $qms = [long]1763550000000
T 'семья: тихо — своё ещё идёт' ($qo.Invoke($null, @($qn.AddMinutes(5), $qn, $false, [long]0, $qms))) $true
T 'семья: тихо — своё кончилось, общего нет' ($qo.Invoke($null, @($qn.AddMinutes(-1), $qn, $false, [long]0, $qms))) $false
T 'семья: тихо — общее из core.txt, пока не выключат' ($qo.Invoke($null, @([datetime]::MinValue, $qn, $true, [long]0, $qms))) $true
T 'семья: тихо — общее до времени в будущем' ($qo.Invoke($null, @([datetime]::MinValue, $qn, $true, [long]($qms + 60000), $qms))) $true
T 'семья: тихо — время общего вышло' ($qo.Invoke($null, @([datetime]::MinValue, $qn, $true, [long]($qms - 1), $qms))) $false
T 'семья: тихо — общее выключено, своё идёт' ($qo.Invoke($null, @($qn.AddMinutes(30), $qn, $false, [long]($qms + 60000), $qms))) $true
$ql = $iwT.GetMethod('QuietLeft', $sf)
T 'семья: «Не беспокоить» — сколько осталось своего' ($ql.Invoke($null, [object[]]@($qn.AddMinutes(179), $false, $null, $qn))) 'осталось 2 ч 59 мин'
T 'семья: «Не беспокоить» — общее до времени' ($ql.Invoke($null, [object[]]@([datetime]::MinValue, $true, $qn.AddMinutes(20), $qn))) 'осталось 20 мин'
T 'семья: «Не беспокоить» — общее без конца' ($ql.Invoke($null, [object[]]@([datetime]::MinValue, $true, $null, $qn))) 'пока не выключите'
T 'семья: «Не беспокоить» — своё важнее общего' ($ql.Invoke($null, [object[]]@($qn.AddMinutes(45), $true, $null, $qn))) 'осталось 45 мин'

# свой значок в трее: нет, пока общий у core.txt, пока при запуске ждём его ответа и когда Kapsula закрывается
$ots = $chT.GetMethod('OwnTrayShown')
T 'семья: свой значок — core.txt нет' ($ots.Invoke($null, @($false, $false, 0))) $true
T 'семья: свой значок — значок у core.txt' ($ots.Invoke($null, @($false, $true, 0))) $false
T 'семья: свой значок — при запуске ждём core.txt' ($ots.Invoke($null, @($false, $false, 2500))) $false
T 'семья: свой значок — ждать больше нечего' ($ots.Invoke($null, @($false, $false, -40))) $true
T 'семья: свой значок — Kapsula закрывается' ($ots.Invoke($null, @($true, $false, 0))) $false

# быстрые действия в общем меню core.txt: не больше четырёх, первым — окно настроек, без «Выхода» и автозапуска
$trs = $chT.GetMethod('TrayState')
T 'семья: быстрые действия для трея core.txt' (HubJson $trs.Invoke($null, @($false, $true))) '{"items":[{"key":"show","label":"Настройки"},{"key":"awake","label":"Не засыпать","check":false},{"key":"lyrics","label":"Тексты песен","check":true},{"key":"shots","label":"Папка со снимками"}]}'
T 'семья: «Не засыпать» включено — с галочкой' ((HubJson $trs.Invoke($null, @($true, $false))) -match '"key":"awake","label":"Не засыпать","check":true') $true
T 'семья: в общем меню не больше четырёх пунктов' ($trs.Invoke($null, @($false, $false))['items'].Length -le 4) $true

# верхняя полоса dock.txt: включена ли она в dock.settings, высота капсулы в покое, kapsula.island и kapsula.menu
$tbo = $chT.GetMethod('TopBarOn')
$dockSet = { param($v) $hubJs.DeserializeObject('{"groups":[{"title":"","items":[{"key":"autoHide","type":"switch","value":true}]},{"title":"Панель","items":[{"key":"topBar","type":"switch","value":' + $v + '}]}]}') }
T 'полоса: в dock.settings включена' ($tbo.Invoke($null, @(,(& $dockSet 'true')))) $true
T 'полоса: в dock.settings выключена' ($tbo.Invoke($null, @(,(& $dockSet 'false')))) $false
T 'полоса: dock.txt отключился (null)' ($tbo.Invoke($null, @(,$null))) $false
T 'полоса: чужой вид настроек' ($tbo.Invoke($null, @(,($hubJs.DeserializeObject('{"groups":"x"}'))))) $false
# автоскрытие полосы (topBarAutoHide): спрятанная полоса места не занимает — для острова её нет
$dockSetAh = { param($top, $ah) $hubJs.DeserializeObject('{"groups":[{"title":"","items":[{"key":"autoHide","type":"switch","value":false}]},{"title":"Панель","items":[{"key":"topBar","type":"switch","value":' + $top + '},{"key":"topBarAutoHide","type":"switch","value":' + $ah + '}]}]}') }
T 'полоса: включена, но с автоскрытием — её нет' ($tbo.Invoke($null, @(,(& $dockSetAh 'true' 'true')))) $false
T 'полоса: включена, автоскрытие выключено — есть' ($tbo.Invoke($null, @(,(& $dockSetAh 'true' 'false')))) $true
T 'полоса: выключена, автоскрытие выключено — нет' ($tbo.Invoke($null, @(,(& $dockSetAh 'false' 'false')))) $false
T 'полоса: выключена и с автоскрытием — нет' ($tbo.Invoke($null, @(,(& $dockSetAh 'false' 'true')))) $false
T 'полоса: без ключа topBarAutoHide и включена — по topBar' ($tbo.Invoke($null, @(,(& $dockSet 'true')))) $true
T 'полоса: без ключа topBarAutoHide и выключена — по topBar' ($tbo.Invoke($null, @(,(& $dockSet 'false')))) $false
# вид дока — выбор view: полоса только у "topbar"; старый переключатель topBar — только если view нет
$dockView = { param($view, $top, $ah) $hubJs.DeserializeObject('{"groups":[{"title":"Вид","items":[{"key":"view","type":"choice","value":"' + $view + '"},{"key":"topBar","type":"switch","value":' + $top + '},{"key":"topBarAutoHide","type":"switch","value":' + $ah + '}]}]}') }
T 'полоса: вид «полоса сверху»' ($tbo.Invoke($null, @(,(& $dockView 'topbar' 'false' 'false')))) $true
T 'полоса: вид «панель» — её нет, даже при старом topBar' ($tbo.Invoke($null, @(,(& $dockView 'panel' 'true' 'false')))) $false
T 'полоса: вид «док» — её нет' ($tbo.Invoke($null, @(,(& $dockView 'dock' 'false' 'false')))) $false
T 'полоса: вид «полоса сверху» с автоскрытием — её нет' ($tbo.Invoke($null, @(,(& $dockView 'topbar' 'false' 'true')))) $false
T 'полоса: автоскрытие dock.txt (autoHide) — не автоскрытие полосы' ($tbo.Invoke($null, @(,($hubJs.DeserializeObject('{"groups":[{"items":[{"key":"autoHide","value":true},{"key":"topBar","value":true}]}]}'))))) $true
T 'полоса: в константе — 32 точки' ($chT.GetField('BarH').GetValue($null)) 32
$bf = $chT.GetMethod('BarFits')
T 'полоса: включена и dock.txt на связи — остров в полосе' ($bf.Invoke($null, @($true, $true, $true))) $true
T 'полоса: dock.txt не на связи — как раньше' ($bf.Invoke($null, @($true, $false, $true))) $false
T 'полоса: выключена — как раньше' ($bf.Invoke($null, @($false, $true, $true))) $false
T 'полоса: остров отцеплен или на другом мониторе — как раньше' ($bf.Invoke($null, @($true, $true, $false))) $false
$rh = $chT.GetMethod('RestHeight')
T 'полоса: высота в покое — ровно полоса' ($rh.Invoke($null, @($true, [double]34, [double]1))) 32
T 'полоса: своя высота повыше — всё равно полоса' ($rh.Invoke($null, @($true, [double]48, [double]1))) 32
T 'полоса: остров крупнее (масштаб 1,3) — на экране те же 32' ([math]::Round($rh.Invoke($null, @($true, [double]34, [double]1.3)) * 1.3, 6)) 32
T 'полоса: без полосы — своя высота' ($rh.Invoke($null, @($false, [double]34, [double]1))) 34
T 'полоса: без полосы — своя высота из настроек' ($rh.Invoke($null, @($false, [double]48, [double]1.3))) 48
$rw = $chT.GetMethod('RestWidth')
T 'полоса: ширина в покое без полосы — капсула и два уха' ($rw.Invoke($null, @([double]190, $false, [double]8))) 206
T 'полоса: ширина в покое в полосе — без ушей, только капсула' ($rw.Invoke($null, @([double]190, $true, [double]8))) 190
$ist = $chT.GetMethod('IslandState')
T 'полоса: kapsula.island в полосе, масштаб 1,25 — капсула без ушей на экране' (HubJson $ist.Invoke($null, @($rw.Invoke($null, @([double]190, $true, [double]8)), [double]1.25, $false))) '{"width":238,"expanded":false}'
T 'полоса: kapsula.island в покое' (HubJson $ist.Invoke($null, @([double]206, [double]1, $false))) '{"width":206,"expanded":false}'
T 'полоса: kapsula.island раскрыт, масштаб 1,25 — ширина на экране вверх' (HubJson $ist.Invoke($null, @([double]206.5, [double]1.25, $true))) '{"width":259,"expanded":true}'
$chg = $chT.GetMethod('Changed'); $memo = [System.Collections.Generic.Dictionary[string,string]]::new()
function IslandSent($w, $exp) {
    $a = New-Object object[] 3; $a[0] = $memo; $a[1] = 'kapsula.island'; $a[2] = $ist.Invoke($null, @([double]$w, [double]1, [bool]$exp))
    $chg.Invoke($null, $a)
}
T 'полоса: kapsula.island — первый раз уходит' (IslandSent 206 $false) $true
T 'полоса: kapsula.island — то же самое второй раз не уходит' (IslandSent 206 $false) $false
T 'полоса: kapsula.island — раскрылся, уходит' (IslandSent 206 $true) $true
T 'полоса: kapsula.island — шире, уходит' (IslandSent 240 $true) $true
T 'полоса: kapsula.island — снова то же, не уходит' (IslandSent 240 $true) $false
$tit = $chT.GetMethod('TrayItems'); $msm = $chT.GetMethod('MenuState'); $mit = $chT.GetMethod('MenuItem')
$trayList = $tit.Invoke($null, @($false, $true, $null, $null, $null, $null))
T 'полоса: kapsula.menu — пункты трея, «Настройки» первым' (HubJson $msm.Invoke($null, @(,$trayList))) '{"processes":["Kapsula"],"items":[{"key":"show","label":"Настройки"},{"key":"awake","label":"Не засыпать","check":false},{"key":"lyrics","label":"Тексты песен","check":true},{"key":"shots","label":"Папка со снимками"}]}'
T 'полоса: kapsula.menu — не больше восьми пунктов' ($msm.Invoke($null, @(,$trayList))['items'].Length -le 8) $true
T 'полоса: kapsula.menu — без «Закрыть»' ((HubJson $msm.Invoke($null, @(,$trayList))) -match '"key":"quit"') $false
T 'полоса: menu.run находит пункт трея' ($mit.Invoke($null, @($trayList, 'lyrics')).Label) 'Тексты песен'
T 'полоса: menu.run — такого пункта нет' ($null -eq $mit.Invoke($null, @($trayList, 'quit'))) $true

# сочетания клавиш для страницы «Клавиши» core.txt: как стоят сейчас; выключенное — пустое и не спорит,
# занятое другой программой (full) остаётся включённым — так в core.txt видно, с чем оно совпало
$hotT = $asm.GetType('Kapsula.Hot')
$hots = [Activator]::CreateInstance(([System.Collections.Generic.List`1]).MakeGenericType($hotT))
function HotOf($key, $name, $mods, $vk, $ok) {
    $h = [Activator]::CreateInstance($hotT)
    $hotT.GetField('Key').SetValue($h, $key); $hotT.GetField('Name').SetValue($h, $name)
    $hotT.GetField('Mods').SetValue($h, [uint32]$mods); $hotT.GetField('Vk').SetValue($h, [uint32]$vk); $hotT.GetField('Ok').SetValue($h, [bool]$ok)
    $hots.Add($h)
}
HotOf 'cmd' 'Строка команд' 0x1 0x20 $true
HotOf 'area' 'Снимок области с разметкой' 0x3 0x53 $true
HotOf 'full' 'Снимок всего экрана' 0x7 0x53 $false
HotOf 'ocr' 'Текст с экрана' 0 0 $true
$ksa = New-Object object[] 1; $ksa[0] = $hots
T 'семья: сочетания для core.txt' (HubJson $chT.GetMethod('KeysState').Invoke($null, $ksa)) '{"keys":[{"id":"cmd","label":"Строка команд","keys":"Alt+Space","on":true},{"id":"area","label":"Снимок области с разметкой","keys":"Ctrl+Alt+S","on":true},{"id":"full","label":"Снимок всего экрана","keys":"Ctrl+Alt+Shift+S","on":true},{"id":"ocr","label":"Текст с экрана","keys":"","on":false}]}'

# уведомление от другого приложения: заголовок до 60 знаков, текст до 200, в одну строку; подпись — имя продукта
$nt = $chT.GetMethod('NotifyText')
$cut60 = $nt.Invoke($null, @(('а' * 61), 60))
T 'семья: заголовок уведомления — до 60 знаков' $cut60.Length 60
T 'семья: обрезанный заголовок кончается «…»' $cut60.EndsWith('…') $true
T 'семья: ровно 60 знаков не режутся' ($nt.Invoke($null, @(('б' * 60), 60))) ('б' * 60)
T 'семья: текст уведомления — до 200 знаков' ($nt.Invoke($null, @(('в' * 500), 200))).Length 200
T 'семья: переводы строк и лишние пробелы — одним пробелом' ($nt.Invoke($null, @("  Можно`r`nосвободить`t 12 ГБ  ", 200))) 'Можно освободить 12 ГБ'
T 'семья: не строка — пусто' ($nt.Invoke($null, @(42, 60))) ''
T 'семья: текста нет — пусто' ($nt.Invoke($null, @($null, 60))) ''
T 'семья: эмодзи на границе пополам не режется' ($nt.Invoke($null, @((('г' * 58) + [char]::ConvertFromUtf32(0x1F9F9) + 'дд'), 60))) (('г' * 58) + '…')
$an = $chT.GetMethod('AppName')
T 'семья: уведомление подписано именем приложения' ($an.Invoke($null, @('metla'))) 'metla.txt'
T 'семья: странное имя отправителя — без подписи' ($an.Invoke($null, @('Metla!'))) ''
# карточка — как у уведомлений Windows: сверху приложение, ниже заголовок и текст; заголовок-название второй раз не пишется
$nc = $chT.GetMethod('NotifyCard')
function Card($app, $title, $text) { $a = [object[]]@([string]$app, [string]$title, [string]$text, $null, $null); [void]$nc.Invoke($null, $a); return $a[3] + ' | ' + $a[4] }
T 'семья: карточка — заголовок совпал с приложением' (Card 'metla.txt' 'metla.txt' 'Можно освободить 12 ГБ') 'metla.txt | Можно освободить 12 ГБ'
T 'семья: карточка — свой заголовок уходит в текст' (Card 'metla.txt' 'Очистка готова' 'Освобождено 12 ГБ') 'metla.txt | Очистка готова — Освобождено 12 ГБ'
T 'семья: карточка — только заголовок' (Card 'aura.txt' 'Обработка голоса включена' '') 'aura.txt | Обработка голоса включена'
T 'семья: карточка — без подписи отправителя' (Card '' '' 'Текст без заголовка') 'Уведомление | Текст без заголовка'
T 'семья: карточка — пустое уведомление не показывается' (Card 'metla.txt' '' '') ' | '
# общий цвет подсветки из hub.theme: «#RRGGBB» — его, null и непонятное — свой
$ta = $chT.GetMethod('ThemeAccent')
# hub.theme разбирается тем же JavaScriptSerializer, что и в HubLink (строки PowerShell в словаре C# не видит)
function ThemeOf($json) { $a = New-Object object[] 1; $a[0] = $hubJs.DeserializeObject($json); return $ta.Invoke($null, $a) }
T 'семья: общий цвет из core.txt' (ThemeOf '{"mode":"dark","accent":"#f08a4b","reducedMotion":false}') '#F08A4B'
T 'семья: общего цвета нет — свой' ("" + (ThemeOf '{"mode":"dark","accent":null,"reducedMotion":false}')) ''
T 'семья: непонятный цвет — свой' ("" + (ThemeOf '{"mode":"dark","accent":"orange","reducedMotion":false}')) ''
T 'семья: тема без цвета — свой' ("" + (ThemeOf '{"mode":"light"}')) ''

# где core.txt показывает настройки kapsula.txt (поле section): ключи те же, переезжает только место
$sof = $chT.GetMethod('SectionOf')
foreach ($c in @(@('autostart', 'startup'), @('autoUpdate', 'startup'), @('share', 'family'), @('hubShare', 'family'), @('hubUnread', 'family'), @('windowsNotify', ''), @('miniPlayer', ''), @('musicEdge', ''), @('showInGames', 'games'), @('fsTrack', 'games'), @('gameLoad', 'games'), @('autoHide', ''), @('walk', ''), @('lyrics', ''))) {
    T "семья: настройка $($c[0]) — раздел core.txt" ("" + $sof.Invoke($null, @($c[0]))) $c[1]
}
$chT.GetMethod('Describe', $sf).Invoke($null, @()) | Out-Null
$pub = @{}; foreach ($g in $chT.GetMethod('Settings').Invoke($null, @())['groups']) { foreach ($i in $g['items']) { $pub[$i['key']] = $i } }
T 'семья: «Показывать остров в играх» — на странице «Игры» core.txt' ($pub['showInGames']['section'] + ' · ' + $pub['showInGames']['label']) 'games · Показывать остров в играх'
T 'семья: «Новый трек поверх игр» по умолчанию включён' $pub['fsTrack']['value'] $true
T 'семья: «Нагрузка в капсуле» по умолчанию выключена' $pub['gameLoad']['value'] $false
T 'семья: автозапуск — в «Запуск и обновления»' $pub['autostart']['section'] 'startup'
T 'семья: автообновление — в «Запуск и обновления»' $pub['autoUpdate']['section'] 'startup'
T 'семья: «Делиться с приложениями dev.txt» — в «Связь между приложениями»' $pub['share']['section'] 'family'
T 'семья: при одинаковых значениях прежние «Показывать…» не публикуются' ($pub.ContainsKey('hubShare') -or $pub.ContainsKey('hubUnread')) $false
T 'семья: «Сезонные наряды» остаются на странице kapsula.txt' $pub['petSeason'].ContainsKey('section') $false

# --- Окно настроек без лишнего (Merged.cs): сводные выборы вместо пар переключателей, строки «пока не трогали — не видно»,
# строки, которые появляются, только когда на что-то влияют, и то же самое в описании для core.txt
$mgT = $asm.GetType('Kapsula.Merged')
$mOn = $mgT.GetMethod('On'); $mChoice = $mgT.GetMethod('Choice'); $mApply = $mgT.GetMethod('Apply'); $mValue = $mgT.GetMethod('Value'); $mIndex = $mgT.GetMethod('Index')
$pairs = $mgT.GetField('All').GetValue($null)
T 'сводные выборы: их шесть' $pairs.Count 6

# значения по умолчанию — те же, что у кода, который эти ключи читает (Store.Get(…) != "0" или == "1")
foreach ($c in @(@('notifications', $false), @('bannersOff', $false), @('steamHideToasts', $true), @('liquid', $true), @('liquidSpectrum', $true), @('hoverMini', $true), @('miniLyricsOnly', $false), @('micDot', $false), @('camDot', $false), @('calendar', $true), @('soonPill', $true), @('hubShare', $true), @('hubUnread', $true), @('ciderRate', $true), @('earbuds', $true), @('twitchOverlay', $false), @('showInGames', $false))) {
    T "сводные выборы: $($c[0]) по умолчанию" ($mOn.Invoke($null, @($c[0], ''))) $c[1]
    T "сводные выборы: $($c[0])='0' — выключено" ($mOn.Invoke($null, @($c[0], '0'))) $false
    T "сводные выборы: $($c[0])='1' — включено" ($mOn.Invoke($null, @($c[0], '1'))) $true
}

# точные сочетания: прежние значения A/B (1 — включено) → вариант. У уточнения (B без A ни на что не влияет) «0/0» и «0/1» —
# один и тот же вариант «выключено»; у двух независимых все четыре сочетания — разные варианты
$want = @{
    'windowsNotify' = @{ '0/0' = 'windows'; '0/1' = 'windows'; '1/0' = 'both'; '1/1' = 'island' }
    'steamNotify'   = @{ '0/0' = 'steam'; '0/1' = 'steam'; '1/0' = 'both'; '1/1' = 'island' }
    'musicEdge'     = @{ '0/0' = 'flat'; '0/1' = 'flat'; '1/0' = 'volume'; '1/1' = 'spectrum' }
    'miniPlayer'    = @{ '0/0' = 'off'; '0/1' = 'off'; '1/0' = 'player'; '1/1' = 'lyrics' }
    'dots'          = @{ '0/0' = 'off'; '1/0' = 'mic'; '0/1' = 'cam'; '1/1' = 'both' }
    'remind'        = @{ '0/0' = 'off'; '1/0' = 'card'; '0/1' = 'countdown'; '1/1' = 'both' }
}
$keysOf = @{ 'windowsNotify' = 'notifications/bannersOff'; 'steamNotify' = 'steamPlugin/steamHideToasts'; 'musicEdge' = 'liquid/liquidSpectrum'; 'miniPlayer' = 'hoverMini/miniLyricsOnly'; 'dots' = 'micDot/camDot'; 'remind' = 'calendar/soonPill' }
$raws = @('', '0', '1', 'x')
foreach ($p in $pairs) {
    $id = $p.Id; $n = $p.Values.Length
    T "сводный выбор $($id): прежние ключи" ($p.A + '/' + $p.B) $keysOf[$id]
    T "сводный выбор $($id): подписей столько же, сколько вариантов" $p.Labels.Length $n
    T "сводный выбор $($id): вариантов три у уточнения и четыре у двух независимых" $n $(if ($p.Tier) { 3 } else { 4 })
    $reached = @{}
    foreach ($ra in $raws) {
        foreach ($rb in $raws) {
            $a = [bool]$mOn.Invoke($null, @($p.A, $ra)); $b = [bool]$mOn.Invoke($null, @($p.B, $rb))
            $c = [int]$mChoice.Invoke($null, @($p, $a, $b)); $reached[$c] = 1
            $ab = "$([int]$a)/$([int]$b)"
            T "сводный выбор $($id): $($p.A)='$ra', $($p.B)='$rb' — вариант" $p.Values[$c] $want[$id][$ab]
            # прежние значения → вариант → те же значения: выбрать то, что уже выбрано, ничего не меняет
            $w = [object[]]@($p, $c, $a, $b); [void]$mApply.Invoke($null, $w)
            T "сводный выбор $($id): $ab → $($p.Values[$c]) → как было" "$([int]$w[2])/$([int]$w[3])" $ab
            # значение для core.txt — туда и обратно
            T "сводный выбор $($id): $ab — значение для core.txt туда и обратно" ($mIndex.Invoke($null, @($p, $mValue.Invoke($null, @($p, $a, $b))))) $c
            # любой вариант из этого состояния: выбран именно он, а «выключено» у уточнения не трогает уточнение
            for ($k = 0; $k -lt $n; $k++) {
                $w = [object[]]@($p, $k, $a, $b); $ok = $mApply.Invoke($null, $w)
                T "сводный выбор $($id): из $ab — вариант $($p.Values[$k])" "$ok $($mChoice.Invoke($null, @($p, $w[2], $w[3])))" "True $k"
                if ($p.Tier -and $k -eq 0) { T "сводный выбор $($id): из $ab «$($p.Labels[0])» не трогает $($p.B)" $w[3] $b }
                if ($p.Tier -and $k -gt 0) { T "сводный выбор $($id): из $ab «$($p.Labels[$k])» ставит $($p.B) явно" $w[3] ($k -eq 2) }
            }
        }
    }
    T "сводный выбор $($id): каждый вариант достижим из прежних значений" $reached.Count $n
    $w = [object[]]@($p, $n, $true, $true)
    T "сводный выбор $($id): несуществующий вариант ничего не меняет" "$($mApply.Invoke($null, $w)) $($w[2]) $($w[3])" 'False True True'
    T "сводный выбор $($id): незнакомое значение от core.txt" ($mIndex.Invoke($null, @($p, 'нет такого'))) -1
    T "сводный выбор $($id): не строка от core.txt" ($mIndex.Invoke($null, @($p, $true))) -1
}

# «Делиться с приложениями dev.txt»: один переключатель, пока hubShare и hubUnread совпадают; разошлись — два прежних
$mShare = $mgT.GetMethod('ShareShown')
foreach ($c in @(@($true, $true, 'share'), @($false, $false, 'share'), @($true, $false, 'hubShare,hubUnread'), @($false, $true, 'hubShare,hubUnread'))) {
    $shown = @(); foreach ($key in @('share', 'hubShare', 'hubUnread')) { if ($mShare.Invoke($null, @($key, $c[0], $c[1]))) { $shown += $key } }
    T "делиться: hubShare=$($c[0]), hubUnread=$($c[1]) — видно" ($shown -join ',') $c[2]
}
T 'делиться: другие ключи не задевает' ($mShare.Invoke($null, @('lyrics', $true, $false))) $true

# «Пока не трогали — не видно»: строка видна, только если значение уже не такое, как по умолчанию
$mUsed = $mgT.GetMethod('Used')
T 'пока не трогали — не видно: семь строк' ($mgT.GetField('Quiet').GetValue($null) -join ',') 'uiaRate,vscodeButton,callMode,font,motion,cascade,followWin'
foreach ($c in @(
    @('uiaRate', '', $true, $false), @('uiaRate', '0', $true, $false), @('uiaRate', '1', $true, $true),
    @('vscodeButton', '', $true, $false), @('vscodeButton', '0', $true, $false), @('vscodeButton', '1', $true, $true),
    @('callMode', '', $true, $false), @('callMode', '0', $true, $false), @('callMode', '1', $true, $true),
    @('font', '', $true, $false), @('font', '   ', $true, $false), @('font', 'Georgia', $true, $true), @('font', 'Cascadia Mono, Consolas', $true, $true),
    @('motion', '', $true, $false), @('motion', '', $false, $false), @('motion', '0', $true, $false), @('motion', '5', $false, $false),
    @('motion', '5', $true, $true), @('motion', '0', $false, $true), @('motion', '3', $true, $true), @('motion', '6', $true, $false), @('motion', '-1', $true, $false), @('motion', 'x', $true, $false),
    @('cascade', '', $true, $false), @('cascade', '1', $true, $false), @('cascade', '0', $true, $true),
    @('followWin', '1', $true, $false), @('followWin', '0', $true, $true), @('followWin', '', $true, $true),
    @('seconds', '', $true, $true), @('seconds', '1', $true, $true))) {
    $sys = if ($c[2]) { '' } else { ', анимации Windows выключены' }
    T "пока не трогали — не видно: $($c[0])='$($c[1])'$sys" ($mUsed.Invoke($null, @($c[0], $c[1], $c[2]))) $c[3]
}
# «Тема как в Windows» видна и по умолчанию, когда перекрывает выбранный цвет: светлая Windows или светлый цвет
$mTheme = $mgT.GetMethod('ThemeRowShown')
foreach ($c in @(@('1', $true, $false, $false), @('1', $false, $false, $true), @('1', $true, $true, $true), @('1', $false, $true, $true), @('0', $true, $false, $true), @('', $true, $false, $true))) {
    T "«Тема как в Windows»: followWin='$($c[0])', Windows тёмная=$($c[1]), выбран светлый=$($c[2])" ($mTheme.Invoke($null, @($c[0], $c[1], $c[2]))) $c[3]
}

# строки, которые появляются, только когда на что-то влияют, — и каждая стоит в своём разделе
$needs = @{}; foreach ($nd in $mgT.GetField('Needs').GetValue($null)) { $needs[$nd[0]] = $nd[1] }
foreach ($c in @(@('Сдвиг текста песни', 'lyrics'), @('Вернуть остров наверх', 'detached'), @('Ключ Cider', 'ciderRate'), @('Канал Twitch', 'twitchOverlay'), @('Чат Twitch и вне игр', 'twitchOverlay'), @('Нагрузка в капсуле во время игры', 'showInGames'), @('Пауза, когда сняли наушники', 'earbuds'), @('Зверёк в переходах', 'eyes'), @('Зверёк гуляет по окнам', 'eyes'), @('Качество камеры', 'camera'), @('Проверка камеры', 'camera'))) {
    T "зависимая строка: «$($c[0])» — только при $($c[1])" $needs[$c[0]] $c[1]
}
foreach ($k in $needs.Keys) { T "зависимая строка: «$k» стоит в разделе" ($secOf.ContainsKey($k)) $true }

# пункты с section при установленном core.txt показывает он, а не окно kapsula.txt
$mVia = $mgT.GetMethod('ViaCore')
foreach ($c in @(@($true, 'autostart', $true), @($true, 'autoUpdate', $true), @($true, 'showInGames', $true), @($true, 'fsTrack', $true), @($true, 'gameLoad', $true), @($true, 'share', $true), @($true, 'hubShare', $true), @($true, 'hubUnread', $true), @($true, 'autoHide', $false), @($true, 'walk', $false), @($true, 'windowsNotify', $false), @($false, 'autostart', $false), @($false, 'share', $false), @($false, 'gameLoad', $false))) {
    T "core.txt установлен=$($c[0]): «$($c[1])» показывает core.txt" ($mVia.Invoke($null, @($c[0], $c[1]))) $c[2]
}

# описание для core.txt: сводные выборы — одним пунктом choice; прежние ключи в описании не видны, но settings.set их принимает
$pubKeys = $chT.GetMethod('Keys').Invoke($null, @($true)); $allKeys = $chT.GetMethod('Keys').Invoke($null, @($false))
foreach ($k in @('autoHide', 'walk', 'windowsNotify', 'miniPlayer', 'musicEdge', 'share', 'lyrics', 'petRide', 'eyes', 'seconds', 'rim', 'shadow', 'petSeason', 'showInGames', 'fsTrack', 'gameLoad', 'autostart', 'autoUpdate')) {
    T "core.txt: «$k» в описании" ($pubKeys -contains $k) $true
}
foreach ($k in @('notifications', 'hoverMini', 'liquid', 'hubShare', 'hubUnread')) {
    T "core.txt: прежний «$k» в описании не виден" ($pubKeys -contains $k) $false
    T "core.txt: прежний «$k» по-прежнему принимается" ($allKeys -contains $k) $true
}
# сценарии core.txt читают текущее значение autoHide и walk из описания — без него сценарий не срабатывает
T 'core.txt: «autoHide» и «walk» для сценариев остаются в описании' (($pubKeys -contains 'autoHide') -and ($pubKeys -contains 'walk')) $true
T 'core.txt: «Уведомления Windows» — выбор из трёх' ($pub['windowsNotify']['type'] + ' ' + (@($pub['windowsNotify']['options'] | ForEach-Object { $_['value'] }) -join ',')) 'choice windows,both,island'
T 'core.txt: подписи вариантов — те же, что в окне' (@($pub['windowsNotify']['options'] | ForEach-Object { $_['label'] }) -join ',') 'Только Windows,Остров и Windows,Только остров'
T 'core.txt: подсказка «Уведомлений Windows» называет вариант так же, как он подписан' ($pub['windowsNotify']['hint'].Contains('«Только остров»')) $true
T 'core.txt: подсказка «Уведомлений Windows» не спорит сама с собой' ($pub['windowsNotify']['hint'].Contains('нигде не сохраняются')) $false
T 'core.txt: «Уведомления Windows» по умолчанию — только в Windows' $pub['windowsNotify']['value'] 'windows'
T 'core.txt: «Мини-плеер при наведении» по умолчанию — обычный' $pub['miniPlayer']['value'] 'player'
T 'core.txt: «Край во время музыки» без настроек — эквалайзер' $pub['musicEdge']['value'] 'spectrum'
T 'core.txt: «Делиться с приложениями dev.txt» — один переключатель на странице «Общие»' ($pub['share']['type'] + ' ' + $pub['share']['section'] + ' ' + $pub['share']['value']) 'switch family True'
T 'core.txt: подпись общего переключателя' $pub['share']['label'] 'Делиться с приложениями dev.txt'

# разметка окна: один раздел «Общее», каждая строка — один раз, каждый раздел — в списке разделов, строки — где их ищут
T 'настройки: раздел «Общее» один' (@($lay | Where-Object { $_[0] -eq 'Общее' }).Count) 1
$rowsAll = @(); foreach ($l in $lay) { for ($i = 1; $i -lt $l.Length; $i++) { if (-not $l[$i].StartsWith('#')) { $rowsAll += $l[$i] } } }
T 'настройки: в разметке каждая строка один раз' (@($rowsAll | Sort-Object -Unique).Count) $rowsAll.Count
foreach ($l in $lay) { T "настройки: раздел «$($l[0])» есть в списке разделов" ($so -contains $l[0]) $true }
foreach ($c in @(@('Скрывать текст уведомлений', 'Уведомления'), @('Секунды в часах', 'Внешний вид'), @('Монитор', 'Поведение'), @('core.txt — лаунчер dev.txt', 'Общее'), @('core.txt: запуск и обновления', 'Общее'), @('core.txt: игры', 'Игры'), @('core.txt: чем делиться', 'Приватность'), @('Выйти из kapsula.txt', 'Общее'), @('Показывать остров в играх', 'Игры'), @('Уведомления Windows', 'Уведомления'), @('Напоминания о событиях', 'Уведомления'), @('Индикаторы камеры и микрофона', 'Приватность'), @('Край во время музыки', 'Музыка'), @('Мини-плеер при наведении', 'Музыка'), @('Уведомления Steam', 'Steam и Discord'), @('Режим звонка', 'Дополнительно'))) {
    T "настройки: «$($c[0])» — в разделе «$($c[1])»" $secOf[$c[0]] $c[1]
}
$sn = $swT.GetMethod('SectionName', $sf)
T 'настройки: прежний раздел «Безопасность» открывается как «Приватность»' ($sn.Invoke($null, @('Безопасность'))) 'Приватность'
T 'настройки: прежний раздел «Вкладки острова» открывается как «Вкладки»' ($sn.Invoke($null, @('Вкладки острова'))) 'Вкладки'
T 'настройки: «Музыка» остаётся «Музыкой»' ($sn.Invoke($null, @('Музыка'))) 'Музыка'
$df = $swT.GetMethod('DemoFor', $sf)
foreach ($c in @(@('Уведомления Windows', 'notif'), @('Скрывать текст уведомлений', 'notif'), @('Напоминания о событиях', 'remind'), @('Индикаторы камеры и микрофона', 'privacy'), @('Зверёк гуляет по окнам', 'walk'))) {
    T "настройки: пример на острове у «$($c[0])»" ($df.Invoke($null, @($c[0]))) $c[1]
}
T 'превью: «Край во время музыки» — сам остров' ($pk.Invoke($null, @('Край во время музыки'))) 0
T 'превью: «Мини-плеер при наведении» — мини-плеер' ($pk.Invoke($null, @('Мини-плеер при наведении'))) 2

# --- Доводка после проверки: «Не беспокоить» переходит к core.txt, только когда он подтвердил; ничего не теряется
$qh = $chT.GetMethod('QuietHandOver')
function HandOver($localMin, $focus, $untilMin, $askedSame) {
    $now = [long]1763550000000
    $end = if ($localMin -gt 0) { $now + [long]($localMin * 60000) } else { [long]0 }
    $until = if ($untilMin -eq 0) { [long]0 } else { $now + [long]($untilMin * 60000) }
    $asked = if ($askedSame) { $end } else { [long]0 }
    $a = [object[]]@($end, $now, [bool]$focus, $until, $asked, 0)
    $r = $qh.Invoke($null, $a)
    return "$r/$($a[5])"
}
T 'не беспокоить: своего нет — ничего' (HandOver 0 $false 0 $false) '0/0'
T 'не беспокоить: своё на 60 мин, у core.txt тихо нет — попросить его на 60' (HandOver 60 $false 0 $false) '2/60'
T 'не беспокоить: своё на 59,5 мин — просим с запасом вверх, 60' (HandOver 59.5 $false 0 $false) '2/60'
T 'не беспокоить: попросили, а core.txt ещё не ответил — своё остаётся' (HandOver 60 $false 0 $true) '0/0'
T 'не беспокоить: core.txt подтвердил на то же время — своё гасится' (HandOver 60 $true 60 $true) '1/0'
T 'не беспокоить: у core.txt «пока не выключат» — своё гасится' (HandOver 60 $true 0 $false) '1/0'
T 'не беспокоить: у core.txt тихо дольше своего — своё гасится' (HandOver 60 $true 180 $false) '1/0'
T 'не беспокоить: у core.txt на полминуты короче — разница не в счёт' (HandOver 60 $true 59.5 $false) '1/0'
T 'не беспокоить: у core.txt короче своего — продлить, а не потерять' (HandOver 60 $true 20 $false) '2/60'
T 'не беспокоить: продлить просили, core.txt решил по-своему — его время главнее' (HandOver 60 $true 20 $true) '1/0'
T 'не беспокоить: у core.txt время уже вышло — попросить заново' (HandOver 60 $true (-1) $false) '2/60'
$qa = $chT.GetMethod('QuietAdopt'); $qnow = [long]1763550000000
T 'не беспокоить: связь пропала, у core.txt было тихо ещё 30 мин — остаётся своим' ($qa.Invoke($null, @([long]($qnow + 1800000), $qnow, [long]0))) ($qnow + 1800000)
T 'не беспокоить: связь пропала, у core.txt было не тихо — своё не меняется' ($qa.Invoke($null, @([long]0, $qnow, [long]0))) 0
T 'не беспокоить: связь пропала, время core.txt уже вышло — своё не меняется' ($qa.Invoke($null, @([long]($qnow - 1), $qnow, [long]0))) 0
T 'не беспокоить: своё и так дольше — не укорачивается' ($qa.Invoke($null, @([long]($qnow + 60000), $qnow, [long]($qnow + 120000)))) 0
$um = $chT.GetMethod('UtcMs'); $fm = $chT.GetMethod('FromUtcMs')
$t0 = [datetime]'2026-11-20 13:45:10'
T 'не беспокоить: время туда и обратно (мс с 1970 года, UTC)' ($fm.Invoke($null, @($um.Invoke($null, @($t0)))).ToString('yyyy-MM-dd HH:mm:ss')) '2026-11-20 13:45:10'
T 'не беспокоить: 1970 год по UTC — ноль' ($um.Invoke($null, @([datetime]::SpecifyKind([datetime]'1970-01-01', 'Utc')))) 0

# свой значок: сколько ещё ждать core.txt при запуске — и через переход счётчика Windows через ноль
$twl = $chT.GetMethod('TrayWaitLeft')
T 'значок: не ждём' ($twl.Invoke($null, @(0, 12345))) 0
T 'значок: ждём ещё 600 мс' ($twl.Invoke($null, @(1000, 400))) 600
T 'значок: ждать больше нечего' (($twl.Invoke($null, @(1000, 1400))) -le 0) $true
T 'значок: счётчик перешёл через ноль — ждём столько же' ($twl.Invoke($null, @(([int]::MinValue + 100), ([int]::MaxValue - 100)))) 201
# уведомления приложений dev.txt: «Не беспокоить» — только история; остров спрятан от игры — карточка ждёт; не теряются
$nr = $chT.GetMethod('NotifyRoute')
foreach ($c in @(@($true, $false, $false, 'history'), @($true, $true, $false, 'history'), @($false, $true, $false, 'hold'), @($false, $true, $true, 'hold'), @($false, $false, $true, 'history'), @($false, $false, $false, 'card'))) {
    T "уведомление: тихо=$($c[0]), остров спрятан от игры=$($c[1]), открыт вопрос Claude=$($c[2])" ($nr.Invoke($null, @($c[0], $c[1], $c[2]))) $c[3]
}
$nm = $chT.GetMethod('NotifyMore')
T 'уведомление: одно — текст как есть' ($nm.Invoke($null, @('Можно освободить 12 ГБ', 0))) 'Можно освободить 12 ГБ'
T 'уведомление: за игру пришло три — последнее и сколько ещё' ($nm.Invoke($null, @('Можно освободить 12 ГБ', 2))) 'Можно освободить 12 ГБ · ещё 2 в истории'
T 'уведомление: без текста — только сколько ещё' ($nm.Invoke($null, @('', 1))) 'ещё 1 в истории'
# свои напоминания острова при «Не беспокоить»: календарь и задачи — тихо в историю; напоминание и таймер — карточкой без звука
$rr = $chT.GetMethod('RemindRoute')
foreach ($c in @(@('calendar', $true, 'history'), @('task', $true, 'history'), @('reminder', $true, 'silent'), @('timer', $true, 'silent'),
    @('calendar', $false, 'card'), @('task', $false, 'card'), @('reminder', $false, 'card'), @('timer', $false, 'card'))) {
    T "напоминание острова: $($c[0]), тихо=$($c[1])" ($rr.Invoke($null, @($c[0], [bool]$c[1]))) $c[2]
}
T 'семья: карточка — заголовок совпал с приложением, текста нет: одна строка, без пустой' (Card 'metla.txt' 'metla.txt' '') 'metla.txt | '

# settings.set от core.txt: что именно сделает каждый ключ (сводный выбор, своё действие пункта или SetFlag)
$plan = $chT.GetMethod('Plan')
foreach ($c in @(
    @('windowsNotify', 'island', 'pair windowsNotify 2'), @('windowsNotify', 'windows', 'pair windowsNotify 0'), @('miniPlayer', 'lyrics', 'pair miniPlayer 2'),
    @('musicEdge', 'flat', 'pair musicEdge 0'), @('musicEdge', 'spectrum', 'pair musicEdge 2'), @('windowsNotify', 'nope', 'такого варианта нет'),
    @('windowsNotify', $true, 'такого варианта нет'), @('notifications', $true, 'flag notifications True'), @('hoverMini', $false, 'flag hoverMini False'),
    @('liquid', $true, 'flag liquid True'), @('hubShare', $false, 'flag hubShare False'), @('hubUnread', $true, 'flag hubUnread True'),
    @('share', $false, 'own share False'), @('autoHide', $true, 'flag autoHide True'), @('walk', $false, 'flag walk False'),
    @('autostart', $true, 'own autostart True'), @('autoUpdate', $false, 'own autoUpdate False'), @('showInGames', $true, 'flag showInGames True'),
    @('fsTrack', $false, 'flag fsTrack False'), @('gameLoad', $true, 'flag gameLoad True'), @('autoHide', 'да', 'нужно «да» или «нет»'), @('nope', $true, 'такой настройки нет'))) {
    T "settings.set $($c[0])=$($c[1])" ($plan.Invoke($null, @($c[0], $c[1]))) $c[2]
}

# сводный выбор пишет только то, что меняется, уточнение — раньше главного, и ровно так, как его писала прежняя строка
$mWrites = $mgT.GetMethod('Writes'); $mRoute = $mgT.GetMethod('Route')
foreach ($p in $pairs) {
    for ($k = -1; $k -le $p.Values.Length; $k++) {
        foreach ($a0 in @($false, $true)) {
            foreach ($b0 in @($false, $true)) {
                $w = [object[]]@($p, $k, $a0, $b0); $ok = $mApply.Invoke($null, $w)
                $want = @(); if ($ok -and $w[3] -ne $b0) { $want += "$($p.B)=$($w[3])" }; if ($ok -and $w[2] -ne $a0) { $want += "$($p.A)=$($w[2])" }
                $got = @($mWrites.Invoke($null, @($p, $k, $a0, $b0)) | ForEach-Object { "$($_.Key)=$($_.Value)" })
                T "сводный выбор $($p.Id): из $([int]$a0)/$([int]$b0) вариант $k — что пишется" ($got -join ';') ($want -join ';')
            }
        }
    }
}
foreach ($c in @(@('bannersOff', 'banners'), @('miniLyricsOnly', 'miniLyrics'), @('steamHideToasts', 'steam'), @('steamPlugin', 'plugin'), @('liquidSpectrum', 'store'), @('micDot', 'store'), @('camDot', 'store'), @('calendar', 'store'), @('soonPill', 'store'), @('notifications', 'flag'), @('liquid', 'flag'), @('hoverMini', 'flag'), @('hubShare', 'flag'), @('hubUnread', 'flag'))) {
    T "сводный выбор: «$($c[0])» ставится как прежней строкой — $($c[1])" ($mRoute.Invoke($null, @($c[0]))) $c[1]
}
# зависимые строки: поиск находит и спрятанную — и говорит, когда она появится; «Выйти» — пока значок у core.txt
$mNote = $mgT.GetMethod('NeedNote')
foreach ($nd in $mgT.GetField('Needs').GetValue($null)) {
    T "поиск: у спрятанной «$($nd[0])» сказано, когда она появится" (($mNote.Invoke($null, @($nd[1]))) -ne 'Появится, когда понадобится.') $true
}
T 'выход: строка «Выйти из kapsula.txt» — только пока значок у core.txt' $needs['Выйти из kapsula.txt'] 'coreTray'
T 'выход: без core.txt поиск ведёт к «Выходу» в меню значка' (($mNote.Invoke($null, @('coreTray'))).Contains('«Выход»')) $true
T 'ошибка: строка «Сообщить об ошибке» — только пока значок у core.txt' $needs['Сообщить об ошибке'] 'coreTrayBug'
T 'ошибка: строка «Сообщить об ошибке» — в «Общем»' $secOf['Сообщить об ошибке'] 'Общее'
T 'ошибка: без core.txt поиск ведёт к пункту меню значка' (($mNote.Invoke($null, @('coreTrayBug'))).Contains('«Сообщить об ошибке…»')) $true
$qw = $iwT.GetMethod('QuitWord')
foreach ($c in @(@('выход', $true), @('Выйти', $true), @('выйти из kapsula', $true), @('закрыть kapsula.txt', $true), @('выход из капсулы', $true), @('quit', $true), @('exit', $true),
    @('выходные', $false), @('закрыть вкладку', $false), @('выход на работу', $false), @('выйти из дома', $false), @('', $false))) {
    T "выход: команда «$($c[0])»" ($qw.Invoke($null, @($c[0]))) $c[1]
}

# переключатели, которые меняют и не в окне (core.txt, меню у часов, клавиши), раз в секунду встают как есть;
# у каждой настройки, которую видит core.txt, в окне то же название — одна настройка, одно имя
$synced = $swT.GetField('Synced').GetValue($null)
foreach ($t in $synced) { T "настройки: «$t» сверяется и стоит в разметке" ($secOf.ContainsKey($t)) $true }
foreach ($f in $chT.GetField('flags', $sf).GetValue($null)) {
    $ft = $f.GetType(); $label = $ft.GetField('Label').GetValue($f)
    if ($null -eq $label -or $null -ne $ft.GetField('Choice').GetValue($f)) { continue }
    T "core.txt: «$label» — то же название в окне, и переключатель там сверяется" ($synced -contains $label) $true
}
# у каждого сверяемого переключателя есть откуда взять значение (окно не создаётся: метод только собирает делегаты)
$swBare = [System.Runtime.Serialization.FormatterServices]::GetUninitializedObject($swT)
$ss = $swT.GetMethod('SwitchSource', [Reflection.BindingFlags]'NonPublic,Instance')
foreach ($t in $synced) { T "настройки: «$t» знает, откуда брать значение" ($null -ne $ss.Invoke($swBare, @($t))) $true }
T 'настройки: «Смена раскладки» меняют только здесь — не сверяется' ($null -eq $ss.Invoke($swBare, @('Смена раскладки'))) $true
$ch = $swT.GetMethod('ColorHint')
T 'цвет острова: без общего цвета — обычная подсказка' ($ch.Invoke($null, @($false))) 'Наведите на цвет — остров сверху сразу покажет его. Клик сохраняет.'
T 'цвет острова: цвет подсветки из core.txt — сказано' (($ch.Invoke($null, @($true))).EndsWith(' Цвет подсветки задаёт core.txt.')) $true
$ca = $chT.GetMethod('CoreArgs')
foreach ($c in @(@('general', '--page general'), @('games', '--page games'), @($null, ''), @('two words', ''), @('app:metla', ''))) {
    T "core.txt: запуск на странице «$($c[0])»" ($ca.Invoke($null, @($c[0]))) $c[1]
}
T 'core.txt: строки «Настраивается в core.txt» — у каждой группы своя' (@($swT.GetField('CoreStartup').GetValue($null), $swT.GetField('CoreGames').GetValue($null), $swT.GetField('CoreFamily').GetValue($null)) | Sort-Object -Unique).Count 3
# --- моды Windhawk в explorer (Explorer.cs): имена, память значков, сопоставление непрочитанного и родной «Пуск»
$exT = $asm.GetType('Kapsula.ExplorerBridge')
$exName = $exT.GetMethod('Name'); $exClean = $exT.GetMethod('CleanSuffix')
T 'explorer: класс окна без проверочного суффикса' ($exName.Invoke($null, @('DevTxt.Kapsula.Bridge', $null))) 'DevTxt.Kapsula.Bridge'
T 'explorer: проверочный суффикс' ($exName.Invoke($null, @('Local\devtxt.kapsula.badges', 't1'))) 'Local\devtxt.kapsula.badges.t1'
T 'explorer: суффикс без лишних знаков' ($exClean.Invoke($null, @('a b\c.1'))) 'abc1'
T 'explorer: пустой суффикс — его нет' ($null -eq $exClean.Invoke($null, @(''))) $true
T 'explorer: размер памяти значков' ($exT.GetField('Size').GetValue($null)) 16780
$kvT = [System.Collections.Generic.KeyValuePair[string,int]]
$exSer = $exT.GetMethod('Serialize')
# список — массивом KeyValuePair: так он доходит до метода как IList, а не разворачивается PowerShell
function ExSer($list) { $a = New-Object object[] 1; if ($null -ne $list) { $a[0] = [System.Collections.Generic.KeyValuePair[string,int][]]$list.ToArray() }; $exSer.Invoke($null, $a) }
$l = New-Object 'System.Collections.Generic.List[System.Collections.Generic.KeyValuePair[string,int]]'
$l.Add((New-Object $kvT 'Discord.exe', 3)); $l.Add((New-Object $kvT 'steam.exe', -1)); $l.Add((New-Object $kvT 'zero.exe', 0)); $l.Add((New-Object $kvT ('x' * 300), 150))
$b = [byte[]](ExSer $l)
T 'значки: длина блока' $b.Length 16780
T 'значки: версии — нули' ([BitConverter]::ToUInt32($b, 0) + [BitConverter]::ToUInt32($b, 4)) 0
T 'значки: записей три (ноль не пишется)' ([BitConverter]::ToUInt32($b, 8)) 3
T 'значки: ключ первой записи — в нижнем регистре' ([Text.Encoding]::Unicode.GetString($b, 12, 22)) 'discord.exe'
T 'значки: после ключа — ноль' ([BitConverter]::ToUInt16($b, 12 + 22)) 0
T 'значки: число первой записи' ([BitConverter]::ToInt32($b, 12 + 520)) 3
T 'значки: вторая запись — со смещения 536' ([Text.Encoding]::Unicode.GetString($b, 12 + 524, 18)) 'steam.exe'
T 'значки: точка — минус один' ([BitConverter]::ToInt32($b, 12 + 524 + 520)) -1
T 'значки: длинный ключ обрезан до 259 знаков' ([Text.Encoding]::Unicode.GetString($b, 12 + 2 * 524, 518)) ('x' * 259)
T 'значки: у длинного ключа в конце ноль' ([BitConverter]::ToUInt16($b, 12 + 2 * 524 + 518)) 0
T 'значки: число больше 99 — как есть' ([BitConverter]::ToInt32($b, 12 + 2 * 524 + 520)) 150
$l2 = New-Object 'System.Collections.Generic.List[System.Collections.Generic.KeyValuePair[string,int]]'
for ($i = 0; $i -lt 40; $i++) { $l2.Add((New-Object $kvT "app$i.exe", 1)) }
$b = [byte[]](ExSer $l2)
T 'значки: больше 32 записей не бывает' ([BitConverter]::ToUInt32($b, 8)) 32
T 'значки: пусто — ноль записей' ([BitConverter]::ToUInt32(([byte[]](ExSer $null)), 8)) 0
$exEnt = $exT.GetMethod('BadgeEntries')
function ExKeys($on, $d, $s) { (@($exEnt.Invoke($null, @($on, $d, $s))) | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join ' ' }
T 'значки: Discord' (ExKeys $true 3 0) 'discord.exe=3 discordptb.exe=3 discordcanary.exe=3 vesktop.exe=3 com.squirrel.discord.discord=3 com.squirrel.discordptb.discordptb=3 com.squirrel.discordcanary.discordcanary=3'
T 'значки: Steam' (ExKeys $true 0 120) 'steam.exe=120 steamwebhelper.exe=120'
T 'значки: выключены — пусто' (ExKeys $false 3 1) ''
T 'значки: нечего показывать — пусто' (ExKeys $true 0 0) ''
$exNs = $exT.GetMethod('NeedNativeStart')
T 'Пуск: открыть не вышло — родной «Пуск»' ($exNs.Invoke($null, @(1, $false))) $true
T 'Пуск: открылась — родного «Пуска» нет' ($exNs.Invoke($null, @(1, $true))) $false
T 'Пуск: закрыли библиотеку — родного «Пуска» нет' ($exNs.Invoke($null, @(2, $false))) $false
T 'Пуск: дребезг — родного «Пуска» нет' ($exNs.Invoke($null, @(0, $false))) $false
$exBw = $exT.GetMethod('BridgeWanted')
T 'Пуск: окно для мода — по умолчанию есть' ($exBw.Invoke($null, @('', $true))) $true
T 'Пуск: настройка выключена — окна нет' ($exBw.Invoke($null, @('0', $true))) $false
T 'Пуск: kapsula.txt не готова — окна нет' ($exBw.Invoke($null, @('1', $false))) $false
$pub = $chT.GetMethod('Keys').Invoke($null, @($true))
T 'core.txt: explorerStart опубликован' ($pub -contains 'explorerStart') $true
T 'core.txt: explorerBadges опубликован' ($pub -contains 'explorerBadges') $true
# строка мода «Пуска» в настройках: когда он откликался — в этом запуске точно, в прошлых — по дню (explorerSeen)
function ExSt($on, $heard, $seen) { (Call 'ExplorerBridge' 'StartStatus' @($on, [datetime]$heard, $seen, [datetime]'2026-12-15 14:40')).Result }
$exNever = 'Мод пока не откликался. Нажмите Win: если открылся обычный «Пуск», мода нет или он выключен в Windhawk.'
T 'мод «Пуска»: настройка выключена — строки нет' (ExSt $false '2026-12-15 14:32' '2026-12-15') ''
T 'мод «Пуска»: откликнулся в этом запуске' (ExSt $true '2026-12-15 14:32' '2026-12-15') 'Мод на связи — откликнулся в 14:32.'
T 'мод «Пуска»: откликнулся вчера, запуск тот же' (ExSt $true '2026-12-14 23:58' '2026-12-14') 'Мод на связи — откликнулся 14 декабря в 23:58.'
T 'мод «Пуска»: откликался сегодня в прошлый запуск' (ExSt $true ([datetime]::MinValue) '2026-12-15') 'Мод откликался сегодня. Нажмите Win, чтобы проверить.'
T 'мод «Пуска»: откликался вчера' (ExSt $true ([datetime]::MinValue) '2026-12-14') 'Мод откликался вчера. Нажмите Win, чтобы проверить.'
T 'мод «Пуска»: откликался давно' (ExSt $true ([datetime]::MinValue) '2026-11-02') 'Мод откликался 2 ноября. Нажмите Win, чтобы проверить.'
T 'мод «Пуска»: откликался в прошлом году' (ExSt $true ([datetime]::MinValue) '2025-11-02') 'Мод откликался 2 ноября 2025. Нажмите Win, чтобы проверить.'
T 'мод «Пуска»: ни разу не откликался' (ExSt $true ([datetime]::MinValue) '') $exNever
T 'мод «Пуска»: испорченный ключ — как не откликался' (ExSt $true ([datetime]::MinValue) 'вчера') $exNever
T 'мод «Пуска»: день из будущего — как не откликался' (ExSt $true ([datetime]::MinValue) '2027-01-01') $exNever
T 'мод «Пуска»: ключ отклика' ($exT.GetField('SeenKey').GetValue($null)) 'explorerSeen'
foreach ($exF in 'StartModId', 'BadgesModId') {
    $exId = $exT.GetField($exF).GetValue($null)
    T "моды: ссылка на исходник $exId" ((Call 'ExplorerBridge' 'ModUrl' @($exId)).Result) "https://github.com/cxxperman/kapsula.txt/blob/main/mods/$exId.wh.cpp"
    T "моды: исходник $exId лежит в mods" (Test-Path (Join-Path $here "mods\$exId.wh.cpp")) $true
}

# --- плеер на острове (PlayerGestures.cs): щелчок по обложке выводит окно плеера — какое окно чьё
function PwScore($src, $proc, $title, $track) { (Call 'PlayerWindow' 'Score' @($src, $proc, $title, $track)).Result }
T 'обложка: окно Spotify' (PwScore 'Spotify.exe' 'Spotify' 'Spotify Premium' 'Song') 1
T 'обложка: окно с играющим треком в заголовке — лучше' (PwScore 'Spotify.exe' 'Spotify' 'Song - Artist' 'Song') 2
T 'обложка: Firefox по хешу своей папки' (PwScore '308046B0AF4A39CB' 'firefox' 'Song – YouTube Music — Mozilla Firefox' 'song') 2
T 'обложка: процесс по имени внутри системного имени' (PwScore 'sh.cider.genten' 'Cider' 'Cider' 'Song') 1
T 'обложка: Spotify из магазина' (PwScore 'SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify' 'Spotify' 'Spotify Premium' '') 1
T 'обложка: чужая программа с тем же словом в заголовке — нет' (PwScore 'Spotify.exe' 'chrome' 'Spotify – Web Player' 'Song') 0
T 'обложка: плеера нет — нет' (PwScore '' 'chrome' 'Song' 'Song') 0
T 'обложка: слишком короткое имя процесса — нет' (PwScore 'Chrome' 'ch' 'Song' 'Song') 0
T 'обложка: Медиаплеер Windows по процессу не узнаётся' (PwScore 'Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic' 'Microsoft.Media.Player' 'Медиаплеер' '') 0
foreach ($c in @(@('Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic', $true), @('AppleInc.AppleMusicWin_nzyj5cx6fw8ey!App', $true), @('Spotify.exe', $false),
                 @('308046B0AF4A39CB', $false), @('Chrome', $false), @('a_b!c d', $false), @('a_b!c"', $false), @('a_b!', $false), @('ab!c_d', $false), @('', $false))) {
    T "обложка: «$($c[0])» — из магазина: $($c[1])" ((Call 'PlayerWindow' 'Packaged' @($c[0])).Result) $c[1]
}
# горизонтальный жест над плеером (TrackSwipe): щелчок колёсика вбок — сразу, тачпад — набрав сдвиг; один трек за жест
$tsT = $asm.GetType('Kapsula.TrackSwipe'); $tsH = $tsT.GetMethod('Horizontal'); $tsV = $tsT.GetMethod('Vertical')
function TsRun($s, [int[]]$deltas, [int[]]$times) { $r = @(); for ($i = 0; $i -lt $deltas.Length; $i++) { $r += $tsH.Invoke($s, @($deltas[$i], $times[$i])) }; $r -join ',' }
$ts = [Activator]::CreateInstance($tsT)
T 'жест: щелчок колёсика вправо — следующий трек' (TsRun $ts @(120) @(1000)) '1'
$ts = [Activator]::CreateInstance($tsT)
T 'жест: щелчок колёсика влево — предыдущий' (TsRun $ts @(-120) @(1000)) '-1'
$ts = [Activator]::CreateInstance($tsT)
T 'жест: колёсико держат наклонённым — один трек' (TsRun $ts @(120, 120, 120, 120) @(1000, 1060, 1120, 1180)) '1,0,0,0'
T 'жест: после паузы — снова' (TsRun $ts @(120) @(1500)) '1'
$ts = [Activator]::CreateInstance($tsT)
T 'жест: тачпад — когда набралось, один раз и без хвоста' (TsRun $ts @(40, 40, 40, 40, 40, 40, 40, 40, 30, 10) @(2000, 2016, 2032, 2048, 2064, 2080, 2096, 2112, 2300, 2540)) '0,0,0,0,0,1,0,0,0,0'
T 'жест: инерция стихла — новый жест в обратную сторону' (TsRun $ts @(-130) @(2900)) '-1'
$ts = [Activator]::CreateInstance($tsT)
T 'жест: короткий увод вбок — ничего' (TsRun $ts @(30, 30, 30) @(3000, 3016, 3032)) '0,0,0'
T 'жест: остаток короткого увода не копится после паузы' (TsRun $ts @(40, 40, 40, 40) @(3400, 3416, 3432, 3448)) '0,0,0,0'
$ts = [Activator]::CreateInstance($tsT)
[void]$tsV.Invoke($ts, @([int]-200, [int]4000))
T 'жест: прокрутка громкости с уводом вбок — трек не листается' (TsRun $ts @(40, 40, 40, 40, 40, 40) @(4016, 4032, 4048, 4064, 4080, 4096)) '0,0,0,0,0,0'
$ts = [Activator]::CreateInstance($tsT)
T 'жест: ноль — ничего' (TsRun $ts @(0) @(5000)) '0'
$ts = [Activator]::CreateInstance($tsT)
T 'жест: на переходе счётчика Windows через край — один жест' (TsRun $ts @(40, 40, 40, 40, 40, 40) @(2147483600, 2147483616, 2147483632, ([int]::MinValue), -2147483632, -2147483616)) '0,0,0,0,0,1'
# тот же жест с Shift — перемотка на 10 секунд (IslandWindow.SwipeSeekTarget), не дальше начала и конца трека
function SST($pos, $dur, $dir) { (Call 'IslandWindow' 'SwipeSeekTarget' @([double]$pos, [double]$dur, [int]$dir)).Result }
T 'жест с Shift: вправо — на 10 секунд вперёд' (SST 65 200 1) 75
T 'жест с Shift: влево — на 10 секунд назад' (SST 65 200 -1) 55
T 'жест с Shift: у начала — к началу, а не в минус' (SST 4 200 -1) 0
T 'жест с Shift: у конца — к концу, не дальше' (SST 195 200 1) 200

# --- запись сцен для README (Scenes.cs): имена сцен и выдуманный звук жидкого края
$gsT = $asm.GetType('Kapsula.GifScenes')
$gsName = $gsT.GetMethod('SceneName')
T 'запись: без --scene — hero' ($gsName.Invoke($null, @([string]$null))) 'hero'
T 'запись: library знакома' ($gsName.Invoke($null, @('library'))) 'library'
T 'запись: pet знакома' ($gsName.Invoke($null, @('pet'))) 'pet'
T 'запись: незнакомая сцена — null' ($null -eq $gsName.Invoke($null, @('nope'))) $true
$gsBands = [double[]]::new(24)
$gsOk = $true; $gsBass = 0.0; $gsTop = 0.0
foreach ($t in 0.0, 0.13, 0.25, 0.5, 1.37, 2.0) {
    $gsArgs = New-Object object[] 2; $gsArgs[0] = [double]$t; $gsArgs[1] = $gsBands; if (-not $gsT.GetMethod('Beat').Invoke($null, $gsArgs)) { $gsOk = $false }
    foreach ($v in $gsBands) { if ($v -lt 0 -or $v -gt 1) { $gsOk = $false } }
    if ($t -eq 0.0) { $gsBass = $gsBands[0] }
    if ($t -eq 0.25) { $gsTop = $gsBands[0] }
    $lv = $gsT.GetMethod('Level').Invoke($null, @([double]$t)); if ($lv -lt 0 -or $lv -gt 1) { $gsOk = $false }
}
T 'запись: выдуманный звук в пределах 0…1' $gsOk $true
T 'запись: бас громче на ударе, чем между ударами' ($gsBass -gt $gsTop) $true
# итог записи: сколько кадров повторяют предыдущий (снимок не успел к своим 40 мс)
$gsSum = $gsT.GetMethod('Summary')
T 'запись: итог — повторы и доля' ($gsSum.Invoke($null, @([int]140, [int]33))) 'кадров: 140, повторяют предыдущий: 33 (24%)'
T 'запись: итог без повторов' ($gsSum.Invoke($null, @([int]150, [int]0))) 'кадров: 150, повторяют предыдущий: 0 (0%)'
T 'запись: итог без кадров — без деления на ноль' ($gsSum.Invoke($null, @([int]0, [int]0))) 'кадров: 0, повторяют предыдущий: 0 (0%)'

# --- матовое стекло и показ острова на снимках: стекло прячет остров от записи, поэтому при «показывать на снимках» оно не включается
function GW($on, $failed, $lite, $show, $cap, $tr = 1, $sv = 0) { (Call 'IslandWindow' 'GlassWorks' @([bool]$on, [bool]$failed, [bool]$lite, [bool]$show, [bool]$cap, [bool]$tr, [bool]$sv)).Result }
T 'стекло: включено — работает' (GW 1 0 0 0 0) $true
T 'стекло: остров показывается на снимках — не работает' (GW 1 0 0 1 0) $false
T 'стекло: проверочный режим --capturable — работает' (GW 1 0 0 1 1) $true
T 'стекло: выключено — не работает' (GW 0 0 0 0 0) $false
T 'стекло: сломалось — не работает' (GW 1 1 0 0 0) $false
T 'стекло: игра — не работает' (GW 1 0 1 0 0) $false
# как панели Windows 11: выключены «Эффекты прозрачности» или включена экономия энергии — панель плотная
T 'стекло: в Windows выключены эффекты прозрачности — не работает' (GW 1 0 0 0 0 0 0) $false
T 'стекло: включена экономия энергии — не работает' (GW 1 0 0 0 0 1 1) $false
T 'стекло: и в проверочном режиме уступает Windows' (GW 1 0 0 1 1 0 0) $false
function TV($v) { (Call 'IslandWindow' 'TransparencyValue' @(, $v)).Result }
T 'прозрачность Windows: 0 — выключена' (TV ([int]0)) $false
T 'прозрачность Windows: 1 — включена' (TV ([int]1)) $true
T 'прозрачность Windows: значения нет — включена, как в самой Windows' (TV $null) $true

# матовое стекло: фон снимается четыре-пять раз в секунду и только на высоту панели (IslandWindow.GlassDue, GlassShotHeight)
function GD($at, $now, $need, $have) { (Call 'IslandWindow' 'GlassDue' @([int]$at, [int]$now, [double]$need, [double]$have)).Result }
function GH($h, $target, $max) { (Call 'IslandWindow' 'GlassShotHeight' @([double]$h, [double]$target, [double]$max)).Result }
T 'стекло: первый снимок — сразу' (GD 0 1000 100 0) $true
T 'стекло: через 100 мс — рано' (GD 1001 1101 100 200) $false
T 'стекло: через 221 мс — пора' (GD 1001 1222 100 200) $true
T 'стекло: панель вытянулась ниже снятого — снимает, не дожидаясь' (GD 1001 1061 300 200) $true
T 'стекло: но не чаще раза в 50 мс' (GD 1001 1041 300 200) $false
T 'стекло: после экрана блокировки — пережидает полторы секунды' (GD 2601 1300 300 0) $false
T 'стекло: переход TickCount через ноль' (GD ([int]::MaxValue - 50) ([int]::MinValue + 200) 100 200) $true
T 'стекло: панель открывается — снимается высота, к которой она растёт, с запасом' (GH 34 370 700) 404
T 'стекло: пружина перелетела — нынешняя высота' (GH 380 370 700) 414
T 'стекло: не больше окна' (GH 690 690 700) 700
function GN($h, $target, $max) { (Call 'IslandWindow' 'GlassNeed' @([double]$h, [double]$target, [double]$max)).Result }
T 'стекло: перелёт пружины и волна края не требуют лишнего снимка' (GD 1001 1061 (GN (370 + 12) 370 700) (GH 34 370 700)) $false
T 'стекло: перешли на высокую страницу — снимок сразу, пружина ещё внизу' (GD 1001 1061 (GN 372 600 700) (GH 34 370 700)) $true
T 'стекло: панель сжимается — нужна нынешняя высота с волной' (GN 600 370 700) 618
T 'стекло: нужная высота — не больше окна' (GN 300 690 700) 700
# уменьшение снимка: растры переиспользуются и дают то же, что и новые (IslandWindow.GlassShrink)
$gsM = $iwT.GetMethod('GlassShrink')
function GlassPic($r, $g, $b) {
    $bmp = New-Object System.Drawing.Bitmap 920, 690, ([System.Drawing.Imaging.PixelFormat]::Format32bppRgb)
    $gr = [System.Drawing.Graphics]::FromImage($bmp); $gr.Clear([System.Drawing.Color]::FromArgb($r, $g, $b)); $gr.FillRectangle([System.Drawing.Brushes]::White, 100, 100, 300, 200); $gr.Dispose()
    return $bmp
}
function Shrink($full, $a) { $a[0] = $full.PSObject.BaseObject; return [Convert]::ToBase64String([byte[]]$gsM.Invoke($null, $a)) }
$gsA = New-Object object[] 3
$gsFirst = Shrink (GlassPic 40 120 200) $gsA
$gsSmall = $gsA[2]
T 'стекло: маленький снимок — 1/46 исходного' "$($gsSmall.Width)x$($gsSmall.Height)" '20x15'
$gsDark = GlassPic 10 10 30
$gsReused = Shrink $gsDark $gsA
T 'стекло: растры того же размера переиспользуются' ([object]::ReferenceEquals($gsA[2], $gsSmall)) $true
T 'стекло: на переиспользованных растрах — тот же снимок, что на новых' $gsReused (Shrink $gsDark (New-Object object[] 3))
T 'стекло: другой фон — другой снимок' ($gsReused -ne $gsFirst) $true

# --- журнал ошибок (Services.cs): та же ошибка в течение часа — счётчиком, сбой связи — одной строкой, отчёт — целыми записями
$stT = $asm.GetType('Kapsula.Store')
T 'журнал: повтор считается в течение часа' ([int]$stT.GetField('LogRepeatMs').GetValue($null)) 3600000
function LgEntry($seen, $where, $ex, $now) { (Call 'Store' 'Entry' @($seen, $where, $ex, [int]$now)).Result }
$lgSeen = New-Object 'System.Collections.Generic.Dictionary[string,int[]]'
try { [void][int]::Parse('не число') } catch { $lgEx = $_.Exception; while ($lgEx.InnerException) { $lgEx = $lgEx.InnerException } }
$lgFirst = LgEntry $lgSeen 'место' $lgEx 1000
T 'журнал: первая запись — с местом' ($lgFirst.StartsWith('[место] System.FormatException: ')) $true
T 'журнал: первая запись — со стеком' ($lgFirst.Contains("`n")) $true
T 'журнал: повтор через минуту не пишется' ($null -eq (LgEntry $lgSeen 'место' $lgEx 61000)) $true
T 'журнал: и через полчаса' ($null -eq (LgEntry $lgSeen 'место' $lgEx 1801000)) $true
T 'журнал: через час — одной строкой со счётчиком' (LgEntry $lgSeen 'место' $lgEx 3601001) ('[место] System.FormatException: ' + $lgEx.Message + ' · повторов с прошлой записи: 2')
T 'журнал: снова через час без пропусков — без счётчика' (LgEntry $lgSeen 'место' $lgEx 7201002) ('[место] System.FormatException: ' + $lgEx.Message)
T 'журнал: в другом месте — своя запись со стеком' ((LgEntry $lgSeen 'другое' $lgEx 7201003).Contains("`n")) $true
T 'журнал: в другом месте повтор тоже не пишется' ($null -eq (LgEntry $lgSeen 'другое' $lgEx 7202003)) $true
$lgSeen2 = New-Object 'System.Collections.Generic.Dictionary[string,int[]]'
[void](LgEntry $lgSeen2 'край' $lgEx ([int]::MaxValue - 500))
T 'журнал: повтор после перехода TickCount через ноль не пишется' ($null -eq (LgEntry $lgSeen2 'край' $lgEx ([int]::MinValue + 500))) $true
$lgNet = New-Object System.Net.WebException('Невозможно разрешить удаленное имя: ''api.open-meteo.com''', [System.Net.WebExceptionStatus]::NameResolutionFailure)
T 'журнал: нет связи — одной строкой' (LgEntry $lgSeen 'погода open-meteo' $lgNet 1000) "[погода open-meteo] нет связи (NameResolutionFailure): Невозможно разрешить удаленное имя: 'api.open-meteo.com'"
foreach ($c in @(@('NameResolutionFailure', $true), @('ConnectFailure', $true), @('Timeout', $true), @('ConnectionClosed', $true), @('SecureChannelFailure', $false), @('ProtocolError', $false), @('ReceiveFailure', $false), @('TrustFailure', $false))) {
    $we = New-Object System.Net.WebException('x', [System.Net.WebExceptionStatus]$c[0])
    T "журнал: $($c[0]) — $(if ($c[1]) { 'одной строкой' } else { 'полностью' })" ((Call 'Store' 'Brief' @($we)).Result) $c[1]
}
T 'журнал: испорченный ответ (InvalidDataException) — полностью' ((Call 'Store' 'Brief' @((New-Object System.IO.InvalidDataException 'x'))).Result) $false
T 'журнал: одна строка из многострочного текста' ((Call 'Store' 'Line' @((New-Object System.Net.WebException("a`r`nb", [System.Net.WebExceptionStatus]::Timeout)))).Result) 'нет связи (Timeout): a b'
$lgLines = [string[]]@(
    '   в хвосте записи, начало которой отрезано',
    'Сб, 12.12.26 09:59:00 [погода MET Norway] нет связи (Timeout): v',
    '12.12.2026 10:00:00 [погода open-meteo] нет связи (NameResolutionFailure): x',
    '12.12.2026 10:05:00 [окно] System.NullReferenceException: y',
    '   в Kapsula.IslandWindow.OnTick()',
    '--- Конец трассировки стека из предыдущего расположения ---',
    '2 раза подряд — продолжение текста, не дата',
    'Timeout 00:00:30 — и это не дата',
    '',
    '12/12/2026 10:06:00 AM [сведения] автозапуск: z',
    '2026-12-12 10:07:00 [наушники] System.Exception: w',
    '')
function LgLast($lines, $n) { $a = New-Object object[] 2; $a[0] = [string[]]$lines; $a[1] = [int]$n; return ,($stT.GetMethod('LastEntries').Invoke($null, $a)) }   # массив строк — мимо Call: тот разворачивает массивы
function LastE($n) { (@(LgLast $lgLines $n)[0] | ForEach-Object { $_.Replace("`r`n", '/') }) -join ' | ' }
T 'журнал: последние две записи — целиком' (LastE 2) '12/12/2026 10:06:00 AM [сведения] автозапуск: z | 2026-12-12 10:07:00 [наушники] System.Exception: w'
T 'журнал: запись со стеком — вместе со стеком' (LastE 3) '12.12.2026 10:05:00 [окно] System.NullReferenceException: y/   в Kapsula.IslandWindow.OnTick()/--- Конец трассировки стека из предыдущего расположения ---/2 раза подряд — продолжение текста, не дата/Timeout 00:00:30 — и это не дата | 12/12/2026 10:06:00 AM [сведения] автозапуск: z | 2026-12-12 10:07:00 [наушники] System.Exception: w'
T 'журнал: обрывок записи в начале отброшен' (LgLast $lgLines 10).Count 5
T 'журнал: дата с днём недели впереди — тоже начало записи' (@(LgLast $lgLines 10)[0][0]) 'Сб, 12.12.26 09:59:00 [погода MET Norway] нет связи (Timeout): v'
T 'журнал: пустой журнал — ни одной записи' (LgLast ([string[]]@('')) 5).Count 0

# --- настройки (Services.cs): запись через временный файл с прежней копией .bak; пустой, испорченный или пропавший файл —
# читается копия. Здесь только чистые функции с путём: сам Store в этом процессе смотрит на настоящую папку настроек
$stTmp = Join-Path ([IO.Path]::GetTempPath()) ('kapsula-store-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $stTmp | Out-Null
$sf = Join-Path $stTmp 'settings.txt'
function StWrite($path, $text) { $a = New-Object object[] 2; $a[0] = [string]$path; $a[1] = [byte[]][Text.Encoding]::UTF8.GetBytes([string]$text); [void]$stT.GetMethod('WriteSafe').Invoke($null, $a) }
function StRead($path) { return ,($stT.GetMethod('Read').Invoke($null, @([string]$path))) }   # словарь — без разворачивания в пары
$stD = New-Object 'System.Collections.Generic.Dictionary[string,string]'
$stD['city'] = 'Москва=центр'; $stD['note'] = "раз`r`nдва"
$stA = New-Object object[] 1; $stA[0] = $stD.PSObject.BaseObject   # словарь — мимо Call: тот развернул бы его в пары
StWrite $sf ($stT.GetMethod('Format').Invoke($null, $stA))
$stR = StRead $sf
T 'настройки: «=» в значении сохраняется' $stR['city'] 'Москва=центр'
T 'настройки: перевод строки в значении — пробелом' $stR['note'] 'раз  два'
T 'настройки: первая запись — без копии' (Test-Path "$sf.bak") $false
StWrite $sf "city=Казань`r`n"
T 'настройки: вторая запись подменяет файл' (StRead $sf)['city'] 'Казань'
T 'настройки: прежний файл — копией .bak' (StRead "$sf.bak")['city'] 'Москва=центр'
T 'настройки: временного файла не осталось' (Test-Path "$sf.tmp") $false
[IO.File]::WriteAllText($sf, '')
T 'настройки: пустой файл — читается копия' (StRead $sf)['city'] 'Москва=центр'
[IO.File]::WriteAllBytes($sf, (New-Object byte[] 64))
T 'настройки: файл из нулей (отключили питание) — читается копия' (StRead $sf)['city'] 'Москва=центр'
Remove-Item $sf
T 'настройки: файл удалили нарочно (сброс) — копия не возвращается' (StRead $sf).Count 0
[IO.File]::WriteAllText("$sf.tmp", "city=Сочи`r`n")
T 'настройки: файл пропал посреди подмены (рядом .tmp) — читается копия' (StRead $sf)['city'] 'Москва=центр'
Remove-Item "$sf.bak"
T 'настройки: ни файла, ни копии — пусто' (StRead $sf).Count 0
Remove-Item "$sf.tmp"
# Подменить не вышло, и запись поверх тоже (файл только для чтения — как занятый антивирусом): временный файл убирается,
# иначе рядом с .bak он выглядел бы оборванной подменой, и удалённый потом нарочно файл вернулся бы из копии
StWrite $sf "city=Омск`r`n"; StWrite $sf "city=Тверь`r`n"
Set-ItemProperty $sf -Name IsReadOnly -Value $true
$stFailed = $false
try { StWrite $sf "city=Пермь`r`n" } catch { $stFailed = $true }
Set-ItemProperty $sf -Name IsReadOnly -Value $false
T 'настройки: файл не записать — ошибка, а не молчание' $stFailed $true
T 'настройки: файл не записать — в нём прежнее' (StRead $sf)['city'] 'Тверь'
T 'настройки: файл не записать — временный файл убран' (Test-Path "$sf.tmp") $false
Remove-Item $sf
T 'настройки: после неудачной записи сброс удалением файла работает' (StRead $sf).Count 0
Remove-Item "$sf.bak"
# Ноль в значении (текст, вставленный в задачу) вырезается при записи: файл с нулём Usable считает испорченным, и после
# двух записей ноль был бы и в файле, и в копии — настройки сбросились бы целиком
$stD0 = New-Object 'System.Collections.Generic.Dictionary[string,string]'
$stD0["task`0"] = "раз`0два"
$stA0 = New-Object object[] 1; $stA0[0] = $stD0.PSObject.BaseObject
$st0 = [string]$stT.GetMethod('Format').Invoke($null, $stA0)
T 'настройки: ноль в значении и ключе не попадает в текст файла' ($st0.IndexOf([char]0) -ge 0) $false
StWrite $sf $st0; StWrite $sf $st0
T 'настройки: значение с нулём читается — без нуля' (StRead $sf)['task'] 'раздва'
T 'настройки: копия .bak после записи с нулём тоже читается' (StRead "$sf.bak")['task'] 'раздва'
# Файл держит другая программа: открыт на запись с общим чтением (резервное копирование) — читается он сам, а не копия;
# занят совсем — три попытки (~200 мс), потом копия
StWrite $sf "city=Тула`r`n"
$stHold = New-Object IO.FileStream $sf, 'Open', 'ReadWrite', 'Read'
T 'настройки: файл открыт другой программой на запись — читается он, а не копия' (StRead $sf)['city'] 'Тула'
$stHold.Dispose()
$stHold = New-Object IO.FileStream $sf, 'Open', 'Read', 'None'
$stSw = [Diagnostics.Stopwatch]::StartNew(); $stBusy = (StRead $sf)['task']; $stSw.Stop()
$stHold.Dispose()
T 'настройки: файл занят совсем — после повторов читается копия' $stBusy 'раздва'
T 'настройки: файл занят совсем — перед копией повторы' ($stSw.ElapsedMilliseconds -ge 150) $true
Remove-Item $sf; Remove-Item "$sf.bak"

# Первый запуск — пустая папка; файл настроек удалили нарочно (сброс) — тоже первый запуск, хоть копия .bak и осталась;
# подмену оборвали (рядом .tmp) — нет. Разные потоки пишут настройки одновременно (окно, погода, сервер Claude Code): ни
# один ключ не теряется, файл читается; то же значение файл не переписывает. Файл цел, а рядом забытый .tmp (запасная
# запись, временный не дали убрать) — Load его убирает. В отдельном процессе со своей папкой (KAPSULA_TEST_STORE)
$stRace = Join-Path $stTmp 'race'
$stChild = @'
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
$st = [Reflection.Assembly]::LoadFile('%EXE%').GetType('Kapsula.Store')
Add-Type -TypeDefinition @"
using System; using System.Reflection; using System.Threading;
public static class StoreRace {
    public static int Run(MethodInfo set, int threads, int each) {
        int errors = 0;
        var list = new Thread[threads];
        for (int t = 0; t < threads; t++) {
            int k = t;
            list[t] = new Thread(delegate() {
                for (int i = 0; i < each; i++)
                    try { set.Invoke(null, new object[] { "k" + k + "_" + i, "v=" + k + "_" + i }); }
                    catch { Interlocked.Increment(ref errors); }
            });
            list[t].Start();
        }
        foreach (var th in list) th.Join();
        return errors;
    }
}
"@
$fr = $st.GetField('Fresh')
function Reload { $fr.SetValue($null, $false); [void]$st.GetMethod('Load').Invoke($null, @()); return $fr.GetValue($null) }
'fresh=' + (Reload)
$set = $st.GetMethod('Set')
$f = $st.GetProperty('SettingsPath').GetValue($null)
[void]$set.Invoke($null, @('a', '1')); [void]$set.Invoke($null, @('a', '2'))
'kept=' + (Reload)
Remove-Item $f
'reset=' + (Reload)
[IO.File]::WriteAllText("$f.tmp", 'a=3')
'cut=' + (Reload)
Remove-Item "$f.tmp"
'errors=' + [StoreRace]::Run($set, 8, 50)
[void]$set.Invoke($null, @('same', '1'))
Remove-Item $f
[void]$set.Invoke($null, @('same', '1'))
'same=' + (Test-Path $f)
[void]$set.Invoke($null, @('same', '2'))
'changed=' + (Test-Path $f)
[IO.File]::WriteAllText("$f.tmp", 'a=9')
$stale = Reload
'stale=' + $stale + '/' + (Test-Path "$f.tmp")
'@
$stChild = $stChild.Replace('%EXE%', $asm.Location.Replace("'", "''"))
$stPsi = New-Object System.Diagnostics.ProcessStartInfo ("$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"), ('-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand ' + [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($stChild)))
$stPsi.UseShellExecute = $false; $stPsi.CreateNoWindow = $true; $stPsi.RedirectStandardOutput = $true; $stPsi.RedirectStandardError = $true
$stPsi.EnvironmentVariables['KAPSULA_TEST_STORE'] = $stRace
$stProc = [Diagnostics.Process]::Start($stPsi)
$stErrTask = $stProc.StandardError.ReadToEndAsync()
$stOut = $stProc.StandardOutput.ReadToEnd()
if (-not $stProc.WaitForExit(120000)) { try { $stProc.Kill() } catch { } }
$stOut = ($stOut -split "`r?`n") | Where-Object { $_ -match '^\w+=' }
T 'настройки: проверка в отдельном процессе прошла (первый запуск, сброс удалением файла, оборванная подмена, гонка потоков, то же значение, забытый .tmp рядом с целым файлом убирается)' ($stOut -join ' ') 'fresh=True kept=False reset=True cut=False errors=0 same=False changed=True stale=False/False'
if (($stOut -join ' ') -ne 'fresh=True kept=False reset=True cut=False errors=0 same=False changed=True stale=False/False') { "      ошибки процесса: $($stErrTask.Result)" }
$stR = StRead (Join-Path $stRace 'settings.txt')
$stMiss = 0
for ($sti = 0; $sti -lt 8; $sti++) { for ($stj = 0; $stj -lt 50; $stj++) { if (-not $stR.ContainsKey("k$($sti)_$stj") -or $stR["k$($sti)_$stj"] -ne "v=$($sti)_$stj") { $stMiss++ } } }
T 'настройки: 8 потоков по 50 записей — ни один ключ не потерян' $stMiss 0
T 'настройки: после гонки временного файла не осталось' (Test-Path (Join-Path $stRace 'settings.txt.tmp')) $false
Remove-Item $stTmp -Recurse -Force -ErrorAction SilentlyContinue

# --- телефон: сервер пульта или камеры не запустился — вместо QR-кода причина и что делать (Phone.StartError)
function PSE($step, $port, $ex) { (Call 'Phone' 'StartError' @($step, [int]$port, $ex)).Result }
T 'телефон: порт занят' (PSE 'порт' 42075 (New-Object System.Net.Sockets.SocketException 10048)) 'Порт 42075 занят другой программой. Закройте её или перезагрузите компьютер и попробуйте ещё раз.'
T 'телефон: Windows не дала открыть порт' ((PSE 'порт' 42074 (New-Object System.Net.Sockets.SocketException 10013)).StartsWith('Windows не дала открыть порт 42074: ')) $true
T 'камера: нет доступа к памяти кадров — что закрыть' (PSE 'общая память' 42074 (New-Object UnauthorizedAccessException)) 'Память кадров камеры занята — закройте Discord, Zoom, OBS и попробуйте ещё раз.'
T 'камера: память кадров не открылась по другой причине' ((PSE 'общая память' 42074 (New-Object System.IO.IOException)).StartsWith('Не удалось открыть память кадров камеры.')) $true
T 'камера: сертификат не создался' ((PSE 'сертификат' 42074 (New-Object System.Security.Cryptography.CryptographicException)).StartsWith('Не удалось создать сертификат')) $true
T 'телефон: причина неизвестна' (PSE 'сервер' 42075 $null) 'Не удалось запустить сервер для телефона. Попробуйте ещё раз.'

# --- телефон: пульт сам выключается через 20 минут без запросов, порт камеры — через 10 минут без телефона (Phone.Idle)
$phT = $asm.GetType('Kapsula.Phone'); $pcT0 = $asm.GetType('Kapsula.PhoneCam')
$phIdle = [int]$phT.GetField('IdleMs').GetValue($null); $pcIdle = [int]$pcT0.GetField('IdleMs').GetValue($null)
T 'пульт: выключается через 20 минут' $phIdle 1200000
T 'камера: порт закрывается через 10 минут' $pcIdle 600000
function PIdle($last, $now, $busy, $limit) { (Call 'Phone' 'Idle' @([int]$last, [int]$now, [int]$busy, [int]$limit)).Result }
T 'простой: минуты не хватает — работает' (PIdle 1000 (1000 + $phIdle - 60000) 0 $phIdle) $false
T 'простой: ровно 20 минут — выключаем' (PIdle 1000 (1000 + $phIdle) 0 $phIdle) $true
T 'простой: телефон подключён — порт камеры не закрываем, сколько бы ни прошло' (PIdle 0 ([int]::MaxValue) 1 $pcIdle) $false
T 'простой: через переполнение счётчика (49 дней) — прошло 11 минут' (PIdle ([int]::MaxValue - 60000) ([int]::MinValue + 600000) 0 $pcIdle) $true
T 'простой: через переполнение счётчика — прошло 5 минут' (PIdle ([int]::MaxValue - 60000) ([int]::MinValue + 240000) 0 $pcIdle) $false

# --- телефон: у камеры свой ключ ссылки, не тот, что у пульта (PhoneCam.KeyName); ключ — 24 случайных знака (Phone.SecretOr)
T 'ключи: пульт — прежний ключ настроек' ($phT.GetField('KeyName').GetValue($null)) 'phoneToken'
T 'ключи: камера — свой ключ настроек' ($pcT0.GetField('KeyName').GetValue($null)) 'camToken'
$k1 = (Call 'Phone' 'SecretOr' @($null)).Result; $k2 = (Call 'Phone' 'SecretOr' @('')).Result
T 'ключи: новый ключ — 24 шестнадцатеричных знака' ($k1 -cmatch '^[0-9a-f]{24}$') $true
T 'ключи: два новых ключа не совпадают' ($k1 -ne $k2) $true
T 'ключи: сохранённый ключ остаётся' ((Call 'Phone' 'SecretOr' @('0123456789abcdef')).Result) '0123456789abcdef'
T 'ключи: испорченный (короткий) ключ заменяется' ((Call 'Phone' 'SecretOr' @('abc')).Result -cmatch '^[0-9a-f]{24}$') $true

# --- телефон: пульт и камера пускают только домашнюю сеть и сам компьютер (Phone.FromLan — одна проверка на оба сервера)
function PhLan($ip) { $ep = $null; if ($ip) { $ep = New-Object System.Net.IPEndPoint ([System.Net.IPAddress]::Parse($ip)), 42075 }; (Call 'Phone' 'FromLan' @($ep)).Result }
foreach ($c in @(@('127.0.0.1', $true), @('127.200.3.4', $true), @('10.0.0.5', $true), @('10.255.255.254', $true), @('192.168.1.20', $true), @('192.169.1.20', $false), @('191.168.1.20', $false),
    @('172.15.255.255', $false), @('172.16.0.1', $true), @('172.31.255.254', $true), @('172.32.0.1', $false), @('8.8.8.8', $false), @('100.64.0.1', $false), @('0.0.0.0', $false),
    @('::ffff:192.168.1.5', $true), @('::ffff:172.31.0.9', $true), @('::ffff:172.32.0.9', $false), @('::ffff:8.8.8.8', $false))) {
    T "телефон: подключение с $($c[0]) — $(if ($c[1]) { 'пускаем' } else { 'нет' })" (PhLan $c[0]) $c[1]
}
T 'телефон: адреса подключения нет — не пускаем' (PhLan $null) $false
$pcCode = Get-Content (Join-Path $here 'src\PhoneCam.cs') -Raw -Encoding UTF8
T 'телефон: камера проверяет подключение той же Phone.FromLan' ($pcCode.Contains('Phone.FromLan(c.Client.RemoteEndPoint)')) $true

# --- телефон: в сети, которую Windows считает общественной, пульт без вашего разрешения не включается (Phone.NetBlockText, Phone.NetCategory)
T 'сеть: общественная — пульт не включается' ((Call 'Phone' 'NetBlockText' @([int]0, 'Кафе')).Result) 'Windows считает сеть «Кафе» общественной — в такой сети пульт не включается. Если это ваша домашняя сеть, сделайте её частной: «Параметры» → «Сеть и Интернет» → свойства сети → «Частная сеть».'
T 'сеть: общественная без имени' ((Call 'Phone' 'NetBlockText' @([int]0, $null)).Result.StartsWith('Windows считает сеть общественной — ')) $true
foreach ($c in @(@(1, 'частная'), @(2, 'сеть домена'), @(-1, 'тип не узнали'))) {
    T "сеть: $($c[1]) — пульт работает" ($null -eq (Call 'Phone' 'NetBlockText' @([int]$c[0], 'Дом')).Result) $true
}
# Пульт слушает все адаптеры: общественная сеть хоть на одном (дом по кабелю + Wi-Fi гостиницы) — пульт не включается (Phone.Stricter)
function PStr($have, $next) { (Call 'Phone' 'Stricter' @([int]$have, [int]$next)).Result }
T 'сеть: первый адаптер — его тип' (PStr -1 1) 1
T 'сеть: частная, потом общественная — общественная' (PStr 1 0) 0
T 'сеть: общественная, потом частная — всё равно общественная' (PStr 0 1) 0
T 'сеть: частная и домена — остаётся первая' (PStr 1 2) 1
T 'сеть: домена и частная — остаётся первая' (PStr 2 1) 2
T 'сеть: общественная с самого начала' (PStr -1 0) 0
# список — мимо Call: там if-выражение раскладывает коллекцию на элементы
function PNetCats($list) { $na = New-Object object[] 2; $na[0] = $list.PSObject.BaseObject; $phT.GetMethod('NetCategories').Invoke($null, $na) }
$nl = New-Object 'System.Collections.Generic.List[string]'
T 'сеть: без адаптеров — тип не узнали' (PNetCats $nl) -1
$nl.Add('не адаптер')
T 'сеть: ни одного настоящего адаптера — тип не узнали' (PNetCats $nl) -1
$nl.Add('{00000000-0000-0000-0000-000000000001}')
T 'сеть: ни одного адаптера в списке сетей Windows — тип не узнали' (PNetCats $nl) -1
T 'сеть: не адаптер — тип не узнали' ((Call 'Phone' 'NetCategory' @('не адаптер', $null)).Result) -1
T 'сеть: адаптера нет в списке сетей Windows — тип не узнали' ((Call 'Phone' 'NetCategory' @('{00000000-0000-0000-0000-000000000001}', $null)).Result) -1
# Настоящий адаптер этого компьютера: тип сети из списка сетей Windows совпадает с тем, что показывает Get-NetConnectionProfile
$lanR = Call 'Phone' 'LanAddress' @($null)
if ($lanR.Result) {
    $catR = Call 'Phone' 'NetCategory' @([string]$lanR.Args[0], $null)
    T 'сеть: тип сети этого компьютера узнали' (@(0, 1, 2) -contains $catR.Result) $true
    try {
        $nic = [System.Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces() | Where-Object { $_.Id -eq $lanR.Args[0] } | Select-Object -First 1
        $prof = Get-NetConnectionProfile -InterfaceIndex $nic.GetIPProperties().GetIPv4Properties().Index -ErrorAction Stop | Select-Object -First 1
        $want = @{ 'Public' = 0; 'Private' = 1; 'DomainAuthenticated' = 2 }["$($prof.NetworkCategory)"]
        T 'сеть: тип совпадает с параметрами Windows' $catR.Result $want
    } catch { }
    # все адаптеры с адресом домашней сети: среди них — адаптер адреса из QR-кода, а общий тип — самый строгий из их типов
    $allA = $phT.GetMethod('LanAdapters').Invoke($null, @())
    T 'сеть: адаптер адреса из QR-кода — среди проверяемых' ($allA -contains [string]$lanR.Args[0]) $true
    $fold = -1
    foreach ($ad in $allA) { $fold = PStr $fold ((Call 'Phone' 'NetCategory' @($ad, $null)).Result) }
    T 'сеть: общий тип всех адаптеров — самый строгий' (PNetCats $allA) $fold
    # разрешённые сети (Phone.NetScan): общественные, которые вы не разрешали, названы своими GUID; разрешили их — пульт
    # их больше не считает общественными
    $sa = New-Object object[] 4; $sa[0] = $allA.PSObject.BaseObject; $sa[1] = ''
    $scan = $phT.GetMethod('NetScan').Invoke($null, $sa)
    T 'разрешённые сети: без разрешений — тот же тип, что и без списка' $scan $fold
    if ($scan -eq 0 -and $sa[3]) {
        $openIds = Call 'Phone' 'NetIds' @([string]$sa[3])
        T 'разрешённые сети: общественные названы GUID' (@($openIds.Result).Count -gt 0 -and ($openIds.Result -join ',') -eq $sa[3]) $true
        $sb = New-Object object[] 4; $sb[0] = $allA.PSObject.BaseObject; $sb[1] = [string]$sa[3]
        T 'разрешённые сети: разрешили все — уже не общественная' ($phT.GetMethod('NetScan').Invoke($null, $sb) -ne 0) $true
        T 'разрешённые сети: разрешили все — спрашивать не о чем' ($null -eq $sb[3]) $true
    } elseif ($scan -ne 0) {
        T 'разрешённые сети: сеть не общественная — спрашивать не о чем' ($null -eq $sa[3]) $true
    }
}

# --- телефон: общественную сеть вы разрешаете один раз, её GUID запоминается в настройках (Phone.NetsKey, NetIds, NetAllowed, NetAllow)
T 'разрешённые сети: новый ключ настроек' ($phT.GetField('NetsKey').GetValue($null)) 'phoneNets'
$gA = '6b29fc40-ca47-1067-b31d-00dd010662da'; $gB = '0f8fad5b-d9cb-469f-a165-70867728950e'; $gC = '7c9e6679-7425-40de-944b-e07fc1f90ae7'
function PIds($s) { (Call 'Phone' 'NetIds' @($s)).Result -join ',' }
T 'разрешённые сети: пусто' (PIds '') ''
T 'разрешённые сети: нет значения' (PIds $null) ''
T 'разрешённые сети: GUID в скобках и прописными — в одном виде' (PIds '{6B29FC40-CA47-1067-B31D-00DD010662DA}') $gA
T 'разрешённые сети: запятая и «|»' (PIds "$gA,$gB|$gC") "$gA,$gB,$gC"
T 'разрешённые сети: без повторов' (PIds "$gA, $gA,{6B29FC40-CA47-1067-B31D-00DD010662DA}") $gA
T 'разрешённые сети: мусор и пустой GUID отбрасываются' (PIds "дом,,$gB,00000000-0000-0000-0000-000000000000,12345") $gB
function PAllowed($list, $id) { (Call 'Phone' 'NetAllowed' @($list, $id)).Result }
T 'разрешённые сети: сеть в списке' (PAllowed "$gB,$gA" $gA) $true
T 'разрешённые сети: та же сеть в другом виде' (PAllowed $gA '{6B29FC40-CA47-1067-B31D-00DD010662DA}') $true
T 'разрешённые сети: другой сети нет в списке' (PAllowed $gA $gB) $false
T 'разрешённые сети: пустой список — ничего не разрешено' (PAllowed '' $gA) $false
T 'разрешённые сети: испорченный id — не разрешён' (PAllowed $gA 'дом') $false
T 'разрешённые сети: несколько id за раз — не одна сеть' (PAllowed "$gA,$gB" "$gA,$gB") $false
function PAllow($list, $ids) { (Call 'Phone' 'NetAllow' @($list, $ids)).Result }
T 'разрешённые сети: первая сеть' (PAllow '' $gA) $gA
T 'разрешённые сети: та же сеть второй раз — без повтора' (PAllow $gA $gA.ToUpperInvariant()) $gA
T 'разрешённые сети: новая — в конец' (PAllow $gA $gB) "$gA,$gB"
T 'разрешённые сети: несколько новых за раз' (PAllow $gA "$gB,$gC") "$gA,$gB,$gC"
T 'разрешённые сети: испорченное в настройках не сохраняется' (PAllow "мусор|$gA" $gB) "$gA,$gB"
T 'разрешённые сети: нечего добавить — список прежний' (PAllow "$gA,$gB" $null) "$gA,$gB"
# вопрос перед включением пульта в общественной сети (Phone.NetAskText)
T 'разрешённые сети: вопрос с именем сети' ((Call 'Phone' 'NetAskText' @('Кафе')).Result) "Windows считает сеть «Кафе» общественной — в ней к пульту могут подключиться и чужие устройства рядом, а защищает его только секретная ссылка из QR-кода. Включить пульт в этой сети?`n`nОтветите «Да» — kapsula.txt запомнит эту сеть и больше не спросит. Если это ваша домашняя сеть, её можно сделать частной: «Параметры» → «Сеть и Интернет» → свойства сети → «Частная сеть»."
$askNo = (Call 'Phone' 'NetAskText' @($null)).Result
T 'разрешённые сети: вопрос без имени сети' ($askNo.StartsWith('Windows считает эту сеть общественной — ') -and $askNo.Contains('Включить пульт в ней?')) $true

# --- камера телефона: у отказа в окне Windows, сбоя установщика и ожидания дольше минуты — разные тексты (PhoneCam.SetupText)
$pcT = $asm.GetType('Kapsula.PhoneCam')
function PCode($name) { [int]$pcT.GetField($name).GetValue($null) }
function PST($install, $code) { (Call 'PhoneCam' 'SetupText' @([bool]$install, [int]$code)).Result }
$pcAll = @('SetupOk', 'SetupDenied', 'SetupFailed', 'SetupTimeout', 'SetupNoStart', 'SetupRunning') | ForEach-Object { PST $true (PCode $_) }
T 'камера: у каждого исхода установки свой текст' @($pcAll | Select-Object -Unique).Count 6
T 'камера: установщик не запустился — без ссылки на его журнал' ((PST $true (PCode 'SetupNoStart')).Contains('kapsula-camsetup.log')) $false
T 'камера: установщик не запустился' (PST $true (PCode 'SetupNoStart')) 'Не удалось запустить установку — попробуйте ещё раз.'
T 'камера: удаление не запустилось' (PST $false (PCode 'SetupNoStart')) 'Не удалось запустить удаление — попробуйте ещё раз.'
T 'камера: прежняя установка ещё идёт' (PST $true (PCode 'SetupRunning')) 'Камера ещё ставится или удаляется — подождите и попробуйте снова.'
T 'камера: журнал установщика — в папке камеры в Program Files, куда без прав администратора не пишут' ($pcT.GetProperty('SetupLogPath').GetValue($null)) ([IO.Path]::Combine([Environment]::GetFolderPath('ProgramFiles'), 'Kapsula Camera', 'kapsula-camsetup.log'))
T 'камера: журнал установщика — не во временной папке' (([string]$pcT.GetProperty('SetupLogPath').GetValue($null)).StartsWith([IO.Path]::GetTempPath(), [StringComparison]::OrdinalIgnoreCase)) $false
T 'камера: установлена' ((PST $true (PCode 'SetupOk')).StartsWith('Готово.')) $true
T 'камера: отказались в окне Windows' (PST $true (PCode 'SetupDenied')) 'Вы отменили запрос Windows. Нажмите ещё раз и в окне Windows выберите «Да».'
T 'камера: сбой установщика — где подробности' ((PST $true (PCode 'SetupFailed')).Contains('kapsula-camsetup.log')) $true
T 'камера: сбой установщика — коротко' (PST $true (PCode 'SetupFailed')) ('Драйвер не установился — закройте программы с камерой и попробуйте ещё раз. Подробности — в ' + $pcT.GetProperty('SetupLogPath').GetValue($null) + '.')
T 'камера: не дождались' (PST $true (PCode 'SetupTimeout')) 'Установка идёт дольше минуты — если Windows открыла своё окно, ответьте в нём. Эта строка обновится, когда всё закончится.'
T 'камера: не дождались — не зовёт повторять, пока установка ещё идёт' ((PST $true (PCode 'SetupTimeout')).Contains('попробуйте ещё раз')) $false
T 'камера: удалена' (PST $false (PCode 'SetupOk')) 'Камера удалена.'
T 'камера: удаление не дождались' (PST $false (PCode 'SetupTimeout')) 'Удаление идёт дольше минуты — если Windows открыла своё окно, ответьте в нём. Эта строка обновится, когда всё закончится.'
# установщик не получает путь журнала со стороны: RunSetup — только «ставить или удалять»
T 'камера: установщик не принимает путь журнала' (@($pcT.GetMethod('RunSetup').GetParameters()).Count) 1
T 'камера: прежнего «Windows не дала прав» нет' (($pcAll -join ' ').Contains('не дала прав')) $false

# --- наушники: «устройство не готово» и «не подключено» — обычное состояние Bluetooth, в журнал не пишется
foreach ($c in @(@('800710DF', $true), @('8007048F', $true), @('80004005', $false), @('80070005', $false))) {
    T "наушники: код 0x$($c[0]) — обычное состояние" ((Call 'Earbuds' 'Expected' @([Convert]::ToInt32($c[0], 16))).Result) $c[1]
}
# --- окна и мониторы
# игра на весь экран — общее правило семьи (Family.cs, копия из kit.txt): ровно на весь монитор, без заголовка и рамки, не развёрнутое
$fsIs = $asm.GetType('DevTxt.FullScreen').GetMethod('Is')
function FsIs($l, $t, $r, $b, $ml, $mt, $mr, $mb, $cap, $max, $thick) { $fsIs.Invoke($null, @([int]$l, [int]$t, [int]$r, [int]$b, [int]$ml, [int]$mt, [int]$mr, [int]$mb, [bool]$cap, [bool]$max, [bool]$thick)) }
T 'весь экран: окно без рамки ровно на монитор — игра' (FsIs 0 0 1920 1080 0 0 1920 1080 0 0 0) $true
T 'весь экран: то же на втором мониторе — игра' (FsIs 1920 0 4480 1440 1920 0 4480 1440 0 0 0) $true
T 'весь экран: развёрнутое окно без заголовка (Steam, Discord) — не игра' (FsIs 0 0 1920 1080 0 0 1920 1080 0 1 0) $false
T 'весь экран: развёрнутое с краями за монитором — не игра' (FsIs -8 -8 1928 1088 0 0 1920 1080 0 0 0) $false
T 'весь экран: окно с заголовком — не игра' (FsIs 0 0 1920 1080 0 0 1920 1080 1 0 0) $false
T 'весь экран: окно с рамкой — не игра' (FsIs 0 0 1920 1080 0 0 1920 1080 0 0 1) $false
T 'весь экран: окно меньше монитора — не игра' (FsIs 0 0 1280 720 0 0 1920 1080 0 0 0) $false

# щелчки сквозь тень острова: над формой (плюс 2 точки) окно ловит мышь, мимо — пропускает
function PM($passing, $over, $held) { (Call 'IslandWindow' 'PassMouse' @([bool]$passing, [bool]$over, [bool]$held)).Result }
T 'тень: курсор над островом — окно ловит мышь' (PM 0 1 0) $false
T 'тень: курсор вернулся на остров — снова ловит' (PM 1 1 0) $false
T 'тень: файл тащат из Проводника на остров — ловит, хоть кнопка и зажата' (PM 1 1 1) $false
T 'тень: курсор ушёл с острова — пропускает' (PM 0 0 0) $true
T 'тень: ушёл с зажатой кнопкой (тянут ползунок) — ловит, пока не отпустят' (PM 0 0 1) $false
T 'тень: щелчок мимо острова — пропускает' (PM 1 0 1) $true
T 'тень: и дальше мимо — пропускает' (PM 1 0 0) $true
$pill = New-Object System.Windows.Media.RectangleGeometry((New-Object System.Windows.Rect(0, 0, 100, 34)), 8, 8)
function OS($x, $y) { (Call 'IslandWindow' 'OverShape' @($pill, (New-Object System.Windows.Point($x, $y)))).Result }
T 'тень: над капсулой' (OS 50 17) $true
T 'тень: в полутора точках под краем — ещё остров' (OS 50 35.5) $true
T 'тень: в трёх точках под краем — уже тень' (OS 50 37) $false
T 'тень: в тени снизу' (OS 50 45) $false
T 'тень: в полутора точках сбоку — ещё остров' (OS -1.5 17) $true
T 'тень: в тени сбоку' (OS -9 17) $false
T 'тень: у скругления, в полуточке от дуги — ещё остров' (OS 2 2) $true
T 'тень: за скруглением — тень' (OS -1.5 -1.5) $false
T 'тень: формы ещё нет — мимо' ((Call 'IslandWindow' 'OverShape' @($null, (New-Object System.Windows.Point(50, 17)))).Result) $false

# смена экранов: разрешение, мониторы, рабочая область — остров встаёт на место заново
function SM($msg, $w) { (Call 'IslandWindow' 'ScreensMessage' @([int]$msg, [IntPtr]$w)).Result }
T 'экраны: сменилось разрешение (WM_DISPLAYCHANGE)' (SM 0x7E 0) $true
T 'экраны: сдвинулась рабочая область (WM_SETTINGCHANGE, SPI_SETWORKAREA)' (SM 0x1A 0x2F) $true
T 'экраны: другая настройка Windows — не в счёт' (SM 0x1A 0) $false
T 'экраны: буфер обмена — не в счёт' (SM 0x31D 0x2F) $false

# тема Windows: светлую или тёмную переключили — остров перекрашивается сразу, не дожидаясь опроса
function TM($msg, $area) { (Call 'IslandWindow' 'ThemeMessage' @([int]$msg, $area)).Result }
T 'тема: Windows переключила светлую или тёмную тему' (TM 0x1A 'ImmersiveColorSet') $true
T 'тема: другая настройка Windows — не в счёт' (TM 0x1A 'Environment') $false
T 'тема: настройка без строки — не в счёт' (TM 0x1A $null) $false
T 'тема: та же строка в другом сообщении — не в счёт' (TM 0x7E 'ImmersiveColorSet') $false

# Alt+F4 (WM_SYSCOMMAND с SC_CLOSE) закрывает только открытое на острове; WM_CLOSE снаружи (taskkill, «Снять задачу») — выход
function UC($msg, $w) { (Call 'IslandWindow' 'UserCloseMessage' @([int]$msg, [IntPtr]$w)).Result }
T 'закрыть: Alt+F4 — закрыть открытое' (UC 0x112 0xF060) $true
T 'закрыть: служебные младшие биты не мешают' (UC 0x112 0xF063) $true
T 'закрыть: «Свернуть» — не оно' (UC 0x112 0xF020) $false
T 'закрыть: WM_CLOSE снаружи — не Alt+F4' (UC 0x10 0) $false

# «Эффекты анимации» Windows: переключили на ходу — остров сразу двигается иначе (Rider.cs, WindowsAnimationsChanged)
function AM($msg, $w) { (Call 'IslandWindow' 'AnimationMessage' @([int]$msg, [IntPtr]$w)).Result }
T 'анимации Windows: переключили «Эффекты анимации»' (AM 0x1A 0x1043) $true
T 'анимации Windows: другая настройка — не в счёт' (AM 0x1A 0x2F) $false
T 'анимации Windows: другое сообщение — не в счёт' (AM 0x7E 0x1043) $false
function OM($saved, $win) { (Call 'IslandWindow' 'OwnMotion' @($saved, [bool]$win)).Result }
T 'движение: своего выбора нет, анимации Windows включены — «Пружина»' (OM $null 1) 0
T 'движение: своего выбора нет, анимации Windows выключены — «Меньше движения»' (OM '' 0) 5
T 'движение: свой выбор остаётся и при выключенных анимациях' (OM '2' 0) 2
T 'движение: неверное значение — как без выбора' (OM '9' 1) 0
T 'движение: неверное значение при выключенных анимациях — «Меньше движения»' (OM 'x' 0) 5
# сдвиги, покачивания и бегущие строки интерфейса смотрят на Still («Меньше движения» или выключенные анимации Windows).
# Характер (пружины) и зверёк — только на выбор: свой «Пружина» или «Желе» при выключенных анимациях Windows остаётся,
# зверёк гуляет и перелетает (без своего выбора характер и так «Меньше движения» — OwnMotion)
$petFiles = @('Rider.cs', 'Walker.cs', 'Petting.cs', 'PetPage.cs')
$motionUse = @(Get-ChildItem (Join-Path $here 'src') -Filter *.cs | Where-Object { $petFiles -notcontains $_.Name } | ForEach-Object { $fn = $_.Name; Select-String -Path $_.FullName -Pattern '\bReducedMotion\b' -CaseSensitive | ForEach-Object { $fn + ':' + $_.LineNumber } })
T 'движение: ReducedMotion — только у характера и зверька, остальное — Still' ($motionUse -join ', ') ''
$walkStill = @(Select-String -Path (Join-Path $here 'src\Walker.cs') -Pattern '\bStill\b' -CaseSensitive | ForEach-Object { 'Walker.cs:' + $_.LineNumber })
T 'движение: прогулка зверька — по выбору характера, а не по анимациям Windows' ($walkStill -join ', ') ''
$springSrc = Get-Content (Join-Path $here 'src\Rider.cs') -Raw -Encoding UTF8
T 'движение: пружины — выбранного характера' ($springSrc -match 'void ApplySpringMotion\(int m\)\s*\{[^}]*switch \(m\)') $true

# шрифт острова: «Как в Windows» — текст начертанием Text, крупные числа — Display; значки — Segoe Fluent Icons
function FF($face, $big) { (Call 'IslandWindow' 'FaceFor' @($face, [bool]$big)).Result }
T 'шрифт: «Как в Windows» — обычный текст начертанием Text' (FF '' 0) 'Segoe UI Variable Text, Segoe UI'
T 'шрифт: «Как в Windows» — крупные числа начертанием Display' (FF $null 1) 'Segoe UI Variable Display, Segoe UI'
T 'шрифт: свой шрифт — и для крупных чисел' (FF 'Georgia' 1) 'Georgia, Segoe UI'
T 'шрифт: пробелы по краям не мешают' (FF ' Bahnschrift ' 0) 'Bahnschrift, Segoe UI'
$iconsF = $asm.GetType('Kapsula.IslandWindow').GetField('Icons', [Reflection.BindingFlags]'NonPublic,Static')
T 'значки острова: Segoe Fluent Icons, на Windows 10 — Segoe MDL2 Assets' $iconsF.GetValue($null).Source 'Segoe Fluent Icons, Segoe MDL2 Assets'
$mdl2Only = @(Select-String -Path (Join-Path $here 'src\IslandWindow.cs'), (Join-Path $here 'src\Pet.cs'), (Join-Path $here 'src\Controls.cs') -Pattern 'FontFamily\("Segoe MDL2 Assets"\)')
T 'значки: в острове, зверьке и плитках нет одного старого набора' $mdl2Only.Count 0

# звук напоминаний, задач, таймера и помодоро — системный звук напоминаний, звук ошибки Windows только запасной (PlayCue)
$cueSrc = (Get-ChildItem (Join-Path $here 'src') -Filter *.cs | ForEach-Object { Get-Content $_.FullName -Raw -Encoding UTF8 }) -join "`n"
T 'звуки: «Восклицание» Windows — только запасной в PlayCue' ([regex]::Matches($cueSrc, 'SystemSounds\.Exclamation').Count) 1
T 'звуки: системный звук напоминаний Windows' ($asm.GetType('Kapsula.IslandWindow').GetField('CueSound').GetValue($null)) 'Notification.Reminder'

# окно настроек: как в Windows 11, курсор-рука — только у ссылок, у кнопок и переключателей — обычная стрелка
$handRows = @(Select-String -Path (Join-Path $here 'src\SettingsWindow.cs') -Pattern 'Cursors\.Hand' -Encoding UTF8 | Where-Object { $_.Line -notmatch 'Hyperlink|Открыть раздел' })
T 'настройки: курсор-рука только у ссылок' $handRows.Count 0

# манифест exe (assets\kapsula.manifest): Windows 10 и 11 — Windows не выдаёт себя программе за Windows 8
$exeText = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes((Resolve-Path $Exe).Path))
T 'exe: в манифесте поддержка Windows 10 и 11' ($exeText.Contains('<supportedOS Id="{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}"/>')) $true
T 'exe: обычные права, без запроса администратора' ($exeText.Contains('level="asInvoker"')) $true

# погода: раз в три часа — только когда прошлая попытка сорвалась из-за связи, а Windows говорит, что интернета нет
function WE($known, $online, $noLink) { (Call 'IslandWindow' 'WeatherEvery' @([bool]$known, [bool]$online, [bool]$noLink)).Result }
T 'погода: обычно — раз в полчаса' (WE 1 1 0) 30
T 'погода: нет интернета и сервисы не ответили — раз в три часа' (WE 1 0 1) 180
T 'погода: Windows пишет «нет интернета», а прогноз загрузился (VPN, прокси) — раз в полчаса' (WE 1 0 0) 30
T 'погода: интернет есть, сервисы не ответили — раз в полчаса' (WE 1 1 1) 30
T 'погода: про интернет ещё не знаем — раз в полчаса' (WE 0 0 1) 30
# погода: сбой связи пишется в журнал только в первой загрузке после удачной
foreach ($c in @(@(0, $true), @(1, $false), @(5, $false))) {
    T "погода: сбой связи после $($c[0]) неудачных загрузок подряд — $(if ($c[1]) { 'в журнал' } else { 'не в журнал' })" ((Call 'Weather' 'LogNow' @([int]$c[0])).Result) $c[1]
}

# «Скоро дождь» (Weather.RainSoon): прошедший час сухой (меньше 30%, сейчас не льёт), в ближайший — 60% и больше;
# не чаще раза в три часа, только с переключателем и городом; у MET Norway вероятностей нет (−1) — молчим
$rnNow = [datetime]'2026-12-15 14:20'
function RS($on, $city, $prev, $next, $code, $last) { (Call 'Weather' 'RainSoon' @([bool]$on, [bool]$city, [double]$prev, [double]$next, [int]$code, [datetime]$last, $rnNow)).Result }
$rnNever = [datetime]::MinValue
T 'дождь: сухо, в ближайший час 70% — предупредить' (RS 1 1 10 70 2 $rnNever) 70
T 'дождь: ровно 60% — предупредить' (RS 1 1 0 60 3 $rnNever) 60
T 'дождь: 59% — нет' (RS 1 1 0 59 3 $rnNever) -1
T 'дождь: прошедший час 30% — уже не сухой' (RS 1 1 30 80 3 $rnNever) -1
T 'дождь: прошедший час 29% — ещё сухой' (RS 1 1 29 80 3 $rnNever) 80
T 'дождь: уже идёт (код 61) — нет' (RS 1 1 10 90 61 $rnNever) -1
T 'дождь: морось (код 51) — нет' (RS 1 1 10 90 51 $rnNever) -1
T 'дождь: туман (код 48) — можно' (RS 1 1 10 90 48 $rnNever) 90
T 'дождь: переключатель выключен — нет' (RS 0 1 10 90 2 $rnNever) -1
T 'дождь: города нет — нет' (RS 1 0 10 90 2 $rnNever) -1
T 'дождь: MET Norway (вероятность −1) — молчим' (RS 1 1 -1 -1 2 $rnNever) -1
T 'дождь: ближайшего часа нет (−1) — молчим' (RS 1 1 10 -1 2 $rnNever) -1
T 'дождь: предупреждали 2 ч 59 мин назад — нет' (RS 1 1 10 90 2 $rnNow.AddMinutes(-179)) -1
T 'дождь: предупреждали ровно 3 ч назад — снова можно' (RS 1 1 10 90 2 $rnNow.AddHours(-3)) 90
T 'дождь: часы перевели назад (прошлый раз «в будущем») — можно' (RS 1 1 10 90 2 $rnNow.AddHours(1)) 90
T 'дождь: 72,4% — 72' (RS 1 1 10 72.4 2 $rnNever) 72
# почасовая вероятность у open-meteo — за предыдущий час: в начале текущего часа — прошедший, следующая — ближайший
$rhM = $asm.GetType('Kapsula.Weather').GetMethod('RainHours')
T 'дождь: часы — прошедший и ближайший' (($rhM.Invoke($null, @([object[]]@(5, 10, 70, 90), 1))) -join ' ') '10 70'
T 'дождь: числа из JSON бывают decimal' (($rhM.Invoke($null, @([object[]]@([decimal]12, [decimal]65), 0))) -join ' ') '12 65'
T 'дождь: ближайшего часа в прогнозе нет — −1' (($rhM.Invoke($null, @([object[]]@(5, 10), 1))) -join ' ') '-1 -1'
T 'дождь: пустое значение в прогнозе — −1' (($rhM.Invoke($null, @([object[]]@(5, $null, 70), 1))) -join ' ') '-1 -1'
T 'дождь: вероятностей в ответе нет — −1' (($rhM.Invoke($null, @($null, 0))) -join ' ') '-1 -1'
foreach ($c in @(@(61, 'Скоро дождь'), @(3, 'Скоро дождь'), @(-1, 'Скоро дождь'), @(80, 'Скоро дождь'), @(71, 'Скоро снег'), @(86, 'Скоро снег'), @(95, 'Скоро гроза'))) {
    T "дождь: заголовок при коде $($c[0]) — «$($c[1])»" ((Call 'Weather' 'RainTitle' @([int]$c[0])).Result) $c[1]
}
T 'дождь: подпись' ((Call 'Weather' 'RainSub' @([int]70)).Result) 'В ближайший час — 70%'
T 'дождь: значок — погода ближайшего часа, если в ней осадки' ((Call 'Weather' 'RainArtCode' @([int]73)).Result) 73
T 'дождь: значок — без осадков в коде всё равно дождь' ((Call 'Weather' 'RainArtCode' @([int]3)).Result) 61
$wdT = $asm.GetType('Kapsula.WeatherData'); $wd0 = [Activator]::CreateInstance($wdT)
T 'дождь: без данных (MET Norway) вероятности −1' "$($wdT.GetField('RainPrevHour').GetValue($wd0)) $($wdT.GetField('RainNextHour').GetValue($wd0)) $($wdT.GetField('CodeNextHour').GetValue($wd0))" '-1 -1 -1'
$svcCode = Get-Content (Join-Path $here 'src\Services.cs') -Raw -Encoding UTF8
T 'дождь: вероятность по часам — в том же запросе к open-meteo' ([regex]::IsMatch($svcCode, '&hourly=[a-z0-9_,]*precipitation_probability')) $true

# --- погода: разбор ответа open-meteo (Weather.ParseOpenMeteo) на сохранённом ответе — Москва, вторник 15 декабря 2026, 14:15.
# Часы: текущий и дальше через три; вероятность осадков за прошедший и ближайший час и погода ближайшего часа — для «Скоро дождь»
$omJson = @'
{"latitude":55.75,"longitude":37.625,"generationtime_ms":0.21,"utc_offset_seconds":10800,"timezone":"Europe/Moscow","timezone_abbreviation":"GMT+3","elevation":144.0,
"current_units":{"time":"iso8601","interval":"seconds","temperature_2m":"°C","apparent_temperature":"°C","weather_code":"wmo code","is_day":"","wind_speed_10m":"m/s","wind_direction_10m":"°","relative_humidity_2m":"%","surface_pressure":"hPa"},
"current":{"time":"2026-12-15T14:15","interval":900,"temperature_2m":-3.4,"apparent_temperature":-8.1,"weather_code":3,"is_day":1,"wind_speed_10m":4.2,"wind_direction_10m":225,"relative_humidity_2m":86,"surface_pressure":1001.3},
"hourly_units":{"time":"iso8601","temperature_2m":"°C","weather_code":"wmo code","surface_pressure":"hPa","is_day":"","precipitation_probability":"%"},
"hourly":{"time":["2026-12-15T00:00","2026-12-15T01:00","2026-12-15T02:00","2026-12-15T03:00","2026-12-15T04:00","2026-12-15T05:00","2026-12-15T06:00","2026-12-15T07:00","2026-12-15T08:00","2026-12-15T09:00","2026-12-15T10:00","2026-12-15T11:00","2026-12-15T12:00","2026-12-15T13:00","2026-12-15T14:00","2026-12-15T15:00","2026-12-15T16:00","2026-12-15T17:00","2026-12-15T18:00","2026-12-15T19:00","2026-12-15T20:00","2026-12-15T21:00","2026-12-15T22:00","2026-12-15T23:00","2026-12-16T00:00","2026-12-16T01:00","2026-12-16T02:00","2026-12-16T03:00","2026-12-16T04:00","2026-12-16T05:00","2026-12-16T06:00","2026-12-16T07:00","2026-12-16T08:00","2026-12-16T09:00","2026-12-16T10:00","2026-12-16T11:00"],
"temperature_2m":[-5.0,-5.2,-5.5,-5.8,-6.0,-6.1,-6.3,-6.2,-5.9,-5.1,-4.3,-3.8,-3.5,-3.4,-3.4,-3.6,-4.0,-4.6,-5.0,-5.3,-5.6,-5.8,-6.0,-6.2,-6.4,-6.5,-6.7,-6.8,-6.9,-7.0,-7.0,-6.8,-6.4,-3.1,0.4,1.6],
"weather_code":[3,3,3,3,3,3,3,3,3,2,2,3,3,3,3,61,61,63,61,3,71,71,73,3,3,3,2,2,1,1,0,0,0,1,1,2],
"surface_pressure":[1003.0,1002.9,1002.8,1002.6,1002.5,1002.4,1002.2,1002.1,1002.0,1001.9,1001.8,1001.6,1001.5,1001.4,1001.3,1000.8,1000.0,999.3,998.9,998.6,998.4,998.3,998.3,998.4,998.6,998.9,999.3,999.8,1000.4,1001.0,1001.7,1002.3,1002.9,1003.4,1003.8,1004.1],
"is_day":[0,0,0,0,0,0,0,0,0,1,1,1,1,1,1,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,1,1,1],
"precipitation_probability":[5,5,3,3,3,0,0,0,3,5,8,10,10,13,10,75,80,85,70,45,60,65,55,30,20,15,10,5,3,0,null,0,0,3,5,8]},
"daily_units":{"time":"iso8601","weather_code":"wmo code","temperature_2m_max":"°C","temperature_2m_min":"°C","sunrise":"iso8601","sunset":"iso8601","uv_index_max":"","precipitation_probability_max":"%","precipitation_sum":"mm"},
"daily":{"time":["2026-12-15","2026-12-16","2026-12-17","2026-12-18","2026-12-19","2026-12-20"],"weather_code":[63,73,3,2,0,71],"temperature_2m_max":[-1.6,-0.8,-4.2,-6.8,-8.1,-2.2],"temperature_2m_min":[-7.2,-7.4,-9.9,-12.3,-14.6,-9.1],
"sunrise":["2026-12-15T08:56","2026-12-16T08:57","2026-12-17T08:58","2026-12-18T08:58","2026-12-19T08:59","2026-12-20T08:59"],"sunset":["2026-12-15T15:57","2026-12-16T15:57","2026-12-17T15:57","2026-12-18T15:57","2026-12-19T15:58","2026-12-20T15:58"],
"uv_index_max":[0.35,0.4,0.3,0.45,0.5,0.3],"precipitation_probability_max":[85,70,15,5,0,40],"precipitation_sum":[1.3,2.1,0.0,0.0,0.0,0.4]}}
'@
$omP = $asm.GetType('Kapsula.Weather').GetMethod('ParseOpenMeteo', [Reflection.BindingFlags]'NonPublic,Static')
function OmParse([string]$json) { $w = [Activator]::CreateInstance($wdT); [void]$omP.Invoke($null, @($json, $w)); return $w }
function OmF($w, $f) { $wdT.GetField($f).GetValue($w) }
function OmN($w, $f) { $wdT.GetField($f).GetValue($w).Count }   # сколько в списке — мимо конвейера: тот развернул бы список
$omW = OmParse $omJson
T 'open-meteo: сейчас — температура, ощущается, код, день, ветер, влажность' ("$(OmF $omW 'Temp') $(OmF $omW 'Feels') $(OmF $omW 'Code') $(OmF $omW 'IsDay') $(OmF $omW 'Wind') $(OmF $omW 'WindDir') $(OmF $omW 'Humidity')") '-3.4 -8.1 3 True 4.2 225 86'
T 'open-meteo: давление в мм рт. ст. и изменение за три часа' ("$([Math]::Round((OmF $omW 'Pressure'), 1)) $([Math]::Round((OmF $omW 'PressureTrend'), 2))") '751 -1.5'
T 'open-meteo: точка росы' ([Math]::Round((OmF $omW 'DewPoint'), 1)) -5.4
T 'open-meteo: часы — с текущего (14:00), дальше через три, восемь колонок' ((OmF $omW 'Hours' | ForEach-Object { $_ -join ' ' }) -join ' | ') '14:00 ☁ −3° 3 1 | 17:00 ☂ −5° 63 0 | 20:00 ❄ −6° 71 0 | 23:00 ☁ −6° 3 0 | 02:00 ⛅ −7° 2 0 | 05:00 ☀ −7° 1 0 | 08:00 ☀ −6° 0 0 | 11:00 ⛅ 2° 2 1'
T 'open-meteo: осадки — прошедший час 10%, ближайший 75%, ближайший час — дождь (61)' ("$(OmF $omW 'RainPrevHour') $(OmF $omW 'RainNextHour') $(OmF $omW 'CodeNextHour')") '10 75 61'
T 'open-meteo: дни — сегодня и дальше по дням недели' ((OmF $omW 'Days' | ForEach-Object { $_ -join ' ' }) -join ' | ') 'Сегодня ☂ −2° −7° 63 | Ср ❄ −1° −7° 73 | Чт ☁ −4° −10° 3 | Пт ⛅ −7° −12° 2 | Сб ☀ −8° −15° 0 | Вс ❄ −2° −9° 71'
T 'open-meteo: сегодня — макс., мин., восход, закат, УФ, осадки; УФ завтра' ("$(OmF $omW 'Max') $(OmF $omW 'Min') $(OmF $omW 'Sunrise') $(OmF $omW 'Sunset') $(OmF $omW 'Uv') $(OmF $omW 'RainProb') $(OmF $omW 'RainMm') $(OmF $omW 'UvTomorrow')") '-1.6 -7.2 08:56 15:57 0.35 85 1.3 0.4'
T 'open-meteo: источник и ошибки нет' ("$(OmF $omW 'Source') [$(OmF $omW 'Error')]") 'Open-Meteo []'
# вероятность ближайшего часа пустая (null) — данных нет, предупреждения не будет; остальной прогноз на месте
$omW2 = OmParse ($omJson.Replace('"precipitation_probability":[5,5,3,3,3,0,0,0,3,5,8,10,10,13,10,75', '"precipitation_probability":[5,5,3,3,3,0,0,0,3,5,8,10,10,13,10,null'))
T 'open-meteo: ближайший час без вероятности — −1, прогноз на месте' ("$(OmF $omW2 'RainPrevHour') $(OmF $omW2 'RainNextHour') $(OmF $omW2 'CodeNextHour') $(OmN $omW2 'Hours') $(OmN $omW2 'Days')") '-1 -1 61 8 6'
# в ответе нет почасовой вероятности (прежний запрос) — −1, «Скоро дождь» молчит
$omW3 = OmParse ($omJson.Replace('"precipitation_probability":[', '"precipitation_probability_x":['))
T 'open-meteo: без почасовой вероятности — −1' ("$(OmF $omW3 'RainPrevHour') $(OmF $omW3 'RainNextHour')") '-1 -1'
# текущий час — последний в прогнозе: ближайшего нет
$omW4 = OmParse ($omJson.Replace('"current":{"time":"2026-12-15T14:15"', '"current":{"time":"2026-12-16T11:15"'))
T 'open-meteo: текущий час последний — ближайшего часа нет' ("$(OmF $omW4 'RainPrevHour') $(OmF $omW4 'RainNextHour') $(OmF $omW4 'CodeNextHour') $(OmN $omW4 'Hours')") '-1 -1 -1 1'
# непонятный ответ — исключение: его ловит Load и пишет «Не удалось получить прогноз…»
$omBad = $false; try { [void](OmParse '{"hourly":{}}') } catch { $omBad = $true }
T 'open-meteo: ответ без «current» — ошибка разбора, а не пустой прогноз' $omBad $true

# --- погода: значки MET Norway — в коды WMO, как у open-meteo (Weather.MetCode); направление ветра (Weather.WindName)
$mcM = $asm.GetType('Kapsula.Weather').GetMethod('MetCode', [Reflection.BindingFlags]'NonPublic,Static')
function MC($s) { $a = New-Object object[] 1; $a[0] = $s; return $mcM.Invoke($null, $a) }
foreach ($c in @(@('clearsky_day', 0), @('clearsky_night', 0), @('fair_polartwilight', 1), @('partlycloudy_night', 2), @('cloudy', 3), @('fog', 45),
    @('lightrain', 61), @('rain', 63), @('heavyrain', 65), @('lightrainshowers_day', 80), @('rainshowers_night', 81), @('heavyrainshowers_day', 82),
    @('sleet', 67), @('heavysleetshowers_night', 67), @('lightsnow', 71), @('snow', 73), @('heavysnow', 75), @('snowshowers_day', 85), @('heavysnowshowers_night', 86),
    @('rainandthunder', 95), @('lightssleetshowersandthunder_day', 95), @('heavysnowandthunder', 95), @('новый_значок', 3), @('', 3), @($null, 3))) {
    T "MET Norway: «$($c[0])» — код $($c[1])" (MC $c[0]) $c[1]
}
foreach ($c in @(@(0, 'С'), @(44, 'СВ'), @(90, 'В'), @(135, 'ЮВ'), @(180, 'Ю'), @(225, 'ЮЗ'), @(270, 'З'), @(315, 'СЗ'), @(337.6, 'С'), @(359, 'С'), @(360, 'С'), @(-90, 'З'), @(765, 'СВ'))) {
    T "ветер: $($c[0])° — $($c[1])" ((Call 'Weather' 'WindName' @([double]$c[0])).Result) $c[1]
}

# уведомления Windows: после первого и второго падения подряд поток поднимается сразу, после третьего — раз в полчаса
function NR($fails, $since) { (Call 'IslandWindow' 'NotifRetry' @([int]$fails, [int]$since)).Result }
T 'уведомления: после первого падения — сразу снова' (NR 1 10000) $true
T 'уведомления: после второго подряд — сразу снова' (NR 2 10000) $true
T 'уведомления: после третьего подряд через десять секунд — нет' (NR 3 10000) $false
T 'уведомления: после трёх подряд через 29 минут — нет' (NR 7 (29 * 60000)) $false
T 'уведомления: после трёх подряд через полчаса — снова' (NR 7 (30 * 60000)) $true

# эквалайзер в капсуле: полоски запускаются один раз — когда их видно и играет музыка — и не перезапускаются на каждое
# обновление плеера; спрятали или пауза — останавливаются (IslandWindow.EqStep: 1 — запустить, -1 — остановить, 0 — ничего)
function EQ($run, $vis, $play) { (Call 'IslandWindow' 'EqStep' @([bool]$run, [bool]$vis, [bool]$play)).Result }
T 'эквалайзер: стали видны при музыке — запустить' (EQ 0 1 1) 1
T 'эквалайзер: уже качаются — обновление плеера их не перезапускает' (EQ 1 1 1) 0
T 'эквалайзер: спрятали (зверёк танцует сам, открыта панель) — остановить' (EQ 1 0 1) -1
T 'эквалайзер: пауза — остановить' (EQ 1 1 0) -1
T 'эквалайзер: спрятаны и стоят — ничего' (EQ 0 0 1) 0
T 'эквалайзер: пауза, стоят — ничего' (EQ 0 1 0) 0

# часы перелётов (IslandWindow.NowMs: прыжок зверька, карточка в историю, окно плавающего острова) идут вперёд
# шагами меньше миллисекунды, а не по 15,6 мс, как Environment.TickCount. Наименьший шаг из 20 замеров — так
# переключение потоков посреди замера проверку не валит
$nm = $iwT.GetMethod('NowMs')
$nmStep = [double]::MaxValue; $nmFwd = $true
for ($i = 0; $i -lt 20; $i++) {
    $a = $nm.Invoke($null, @()); $b = $a; $n = 0
    while ($b -eq $a -and $n -lt 100000) { $b = $nm.Invoke($null, @()); $n++ }
    if ($b -le $a) { $nmFwd = $false }
    $nmStep = [Math]::Min($nmStep, $b - $a)
}
T 'часы перелётов идут вперёд' $nmFwd $true
T 'часы перелётов: шаг меньше миллисекунды' ($nmStep -lt 1) $true

# «Загрузки» (IslandWindow.TempDownloads): раз в секунду — только временные файлы браузеров по маске, а не вся папка
$tmpDl = Join-Path ([IO.Path]::GetTempPath()) ('kapsula-dl-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $tmpDl | Out-Null
foreach ($n in 'a.crdownload', 'b.part', 'c.opdownload', 'd.download', 'e.txt', 'f.partial', 'g.mkv', 'h.part.txt') { 'x' | Set-Content (Join-Path $tmpDl $n) }
T 'загрузки: только временные файлы браузеров' (((Call 'IslandWindow' 'TempDownloads' @([string]$tmpDl)).Result | ForEach-Object { [IO.Path]::GetFileName($_) } | Sort-Object) -join ',') 'a.crdownload,b.part,c.opdownload,d.download'
Remove-Item -Recurse -Force $tmpDl

# откуда скопировано (IslandWindow.ProcessExe): путь к exe процесса — у системы, без снимка всех процессов
T 'буфер: путь к exe своего процесса' ((Call 'IslandWindow' 'ProcessExe' @([uint32]$PID)).Result) ((Get-Process -Id $PID).Path)
T 'буфер: процесса нет — null' ($null -eq (Call 'IslandWindow' 'ProcessExe' @([uint32]0)).Result) $true

# отметка Windows «не класть в журнал буфера» (IslandWindow.ClipNoHistory, формат CanIncludeInClipboardHistory):
# DWORD 0 — не запоминаем, 1 — запоминаем; отметка есть, но не читается — тоже не запоминаем
function ClipNH($v) { (Call 'IslandWindow' 'ClipNoHistory' @(,$v)).Result }
T 'буфер: CanIncludeInClipboardHistory = 0 — не запоминаем' (ClipNH (New-Object IO.MemoryStream (,[byte[]](0, 0, 0, 0)))) $true
T 'буфер: CanIncludeInClipboardHistory = 1 — запоминаем' (ClipNH (New-Object IO.MemoryStream (,[byte[]](1, 0, 0, 0)))) $false
T 'буфер: отметка массивом байтов' (ClipNH ([byte[]](0, 0, 0, 0))) $true
T 'буфер: отметка числом 1 — запоминаем' (ClipNH ([int]1)) $false
T 'буфер: отметку не прочитать — не запоминаем' (ClipNH $null) $true
T 'буфер: отметка короче DWORD — не запоминаем' (ClipNH (New-Object IO.MemoryStream (,[byte[]](1)))) $true

# захват экрана (IslandWindow.CaptureAffinity): 0 — виден, 17 (WDA_EXCLUDEFROMCAPTURE) — скрыт. Во время демки Discord
# остров скрыт и при «Показывать остров на скриншотах»: в трансляцию не попадают личные сообщения
T 'захват: по умолчанию скрыт' (Call 'IslandWindow' 'CaptureAffinity' @($false, $false, $false, $false)).Result 17
T 'захват: «на скриншотах» — виден' (Call 'IslandWindow' 'CaptureAffinity' @($false, $true, $false, $false)).Result 0
T 'захват: «на скриншотах», но идёт демка — скрыт' (Call 'IslandWindow' 'CaptureAffinity' @($false, $true, $false, $true)).Result 17
T 'захват: «на скриншотах», открыто матовое стекло — скрыт' (Call 'IslandWindow' 'CaptureAffinity' @($false, $true, $true, $false)).Result 17
T 'захват: проверочная копия видна и во время демки' (Call 'IslandWindow' 'CaptureAffinity' @($true, $false, $false, $true)).Result 0

# Qwen (QwenLocal): llama.cpp и модели закреплены — прямые адреса выпуска и коммита, у каждого файла своя SHA-256
$qT = $asm.GetType('Kapsula.QwenLocal')
$llTag = $qT.GetField('LlamaTag').GetValue($null)
$llBase = "https://github.com/ggml-org/llama.cpp/releases/download/$llTag/"
foreach ($k in 'vulkan', 'cuda-12', 'cuda-13') {
    $r = Call 'QwenLocal' 'PinnedEngine' @($k, $null, $null, $null, $null)
    T "qwen: движок $k — прямой адрес выпуска $llTag" ($r.Args[1].StartsWith($llBase + "llama-$llTag-bin-win-$k") -and $r.Args[1].EndsWith('-x64.zip')) $true
    T "qwen: движок $k — SHA-256" ($r.Args[2] -cmatch '^[0-9a-f]{64}$') $true
    if ($k -eq 'vulkan') { T 'qwen: у Vulkan нет библиотек CUDA' ($null -eq $r.Args[3] -and $null -eq $r.Args[4]) $true }
    else {
        T "qwen: библиотеки CUDA $k — из того же выпуска" ($r.Args[3].StartsWith($llBase + "cudart-llama-bin-win-$k.")) $true
        T "qwen: библиотеки CUDA $k — SHA-256" ($r.Args[4] -cmatch '^[0-9a-f]{64}$') $true
    }
}
$qBad = $false
try { Call 'QwenLocal' 'PinnedEngine' @('rocm', $null, $null, $null, $null) | Out-Null } catch { $qBad = $true }
T 'qwen: неизвестный движок — ошибка, а не пустой адрес' $qBad $true
foreach ($m in $qT.GetField('Models').GetValue($null)) {
    T "qwen: модель $($m.Id) — коммит" ($m.Rev -cmatch '^[0-9a-f]{40}$') $true
    T "qwen: модель $($m.Id) — SHA-256 модели и зрения" (($m.Sha -cmatch '^[0-9a-f]{64}$') -and ($m.ProjSha -cmatch '^[0-9a-f]{64}$') -and $m.Sha -ne $m.ProjSha) $true
    T "qwen: модель $($m.Id) — адрес из коммита, а не из main" ((Call 'QwenLocal' 'HfUrl' @($m.Repo, $m.Rev, $m.File)).Result) "https://huggingface.co/$($m.Repo)/resolve/$($m.Rev)/$($m.File)?download=true"
}
$qFile = [IO.Path]::GetTempFileName()
[IO.File]::WriteAllBytes($qFile, [byte[]](@(1..255) + @(0..200)))
T 'qwen: SHA-256 файла как у Get-FileHash' ((Call 'QwenLocal' 'FileSha256' @([string]$qFile)).Result) ((Get-FileHash $qFile -Algorithm SHA256).Hash.ToLowerInvariant())
Remove-Item -Force $qFile

# --- Окно настроек и приветствие с клавиатуры и для экранного диктора (Design.cs: A11y, Pressable); растягиваемое окно;
# кнопки острова открывают настройки на нужной строке (SettingsWindow.Place)
$bfS = [Reflection.BindingFlags]'Public,NonPublic,Static'
function In4($x, $y) { (Call 'A11y' 'Inside' @([double]$x, [double]$y, [double]80, [double]30)).Result }
T 'кнопка: отпустили над ней — нажатие' (In4 10 5) $true
T 'кнопка: отпустили на самом краю — нажатие' (In4 80 30) $true
T 'кнопка: увели курсор вправо — передумали' (In4 81 5) $false
T 'кнопка: увели курсор вверх — передумали' (In4 10 -1) $false
$stepM = $asm.GetType('Kapsula.A11y').GetMethod('Step')   # массив — прямо в Invoke: Call развернул бы его в object[]
function St([bool[]]$shown, $from, $dir) { $stepM.Invoke($null, @($shown, [int]$from, [int]$dir)) }
T 'стрелки: вниз — следующий раздел' (St @($true, $true, $true) 0 1) 1
T 'стрелки: спрятанный раздел пропускается' (St @($true, $false, $true) 0 1) 2
T 'стрелки: вверх с первого — остаётся на месте' (St @($true, $true) 0 -1) 0
T 'стрелки: вниз с последнего видимого — остаётся на месте' (St @($true, $true, $false) 1 1) 1
T 'стрелки: Home — первый видимый' (St @($false, $true, $true) -1 1) 1
T 'стрелки: End — последний видимый' (St @($true, $true, $false) 3 -1) 1
T 'рамка фокуса: стиль собирается' ($null -ne (Call 'A11y' 'Ring' @([double]4)).Result) $true
T 'рамка фокуса: одна на одно скругление' ([object]::ReferenceEquals((Call 'A11y' 'Ring' @([double]10)).Result, (Call 'A11y' 'Ring' @([double]10)).Result)) $true

function SK($cur, $min, $max, $step, $steps) { (Call 'SettingsWindow' 'SliderKey' @([double]$cur, [double]$min, [double]$max, [double]$step, [int]$steps)).Result }
T 'ползунок: стрелка вправо — шаг вперёд' (SK 100 0 240 4 1) 104
T 'ползунок: стрелка влево — шаг назад' (SK 100 0 240 4 -1) 96
T 'ползунок: выше верхнего края не уходит' (SK 60 34 60 1 1) 60
T 'ползунок: ниже нижнего края не уходит' (SK 0.8 0.8 2 0.05 -1) 0.8
T 'ползунок: значение не по сетке встаёт на сетку' (SK 101 0 240 4 1) 104
T 'ползунок: размер 100% → 105%' ([math]::Round((SK 1 0.8 2 0.05 1), 4)) 1.05

function WS($w, $h) { ((Call 'SettingsWindow' 'WindowSize' @([double]$w, [double]$h)).Result) -join ' ' }
T 'окно настроек: обычный экран — 840×700, сжать можно до 840×520' (WS 1920 1040) '840 700 840 520'
T 'окно настроек: невысокий экран — окно не выше рабочей области' (WS 1366 600) '840 584 840 520'
T 'окно настроек: совсем низкий экран — предел не выше самого окна' (WS 1366 480) '840 464 840 464'
T 'окно настроек: узкий экран — не шире рабочей области' (WS 800 1040) '800 700 800 520'

$layA = $asm.GetType('Kapsula.SettingsWindow').GetField('Layout', $bfS).GetValue($null)
$secA = @{}; foreach ($l in $layA) { foreach ($t in $l) { $secA[$t] = $l[0] } }
function PL($what, $prov) { ((Call 'SettingsWindow' 'Place' @([string]$what, [string]$prov)).Result) -join ' / ' }
T 'остров → настройки: «Свой ключ…» при Claude' (PL 'key' 'Claude') 'Нейросети / Ключ Claude API'
T 'остров → настройки: «Свой ключ…» при Gemini' (PL 'key' 'Gemini') 'Нейросети / Ключ Gemini API'
T 'остров → настройки: у Qwen ключа нет — его скачивание' (PL 'key' 'Qwen') 'Нейросети / Скачать на компьютер'
T 'остров → настройки: «Настройки…», когда сайт чата не открылся' (PL 'chat' 'Claude') 'Нейросети / Кто отвечает в чате'
T 'остров → настройки: «Подключить в настройках» у Claude Code' (PL 'claudeCode' '') 'Нейросети / Claude Code на острове'
T 'остров → настройки: «Подробнее» у Discord' (PL 'discord' '') 'Steam и Discord / Discord через Vencord'
foreach ($w in @(@('key', 'Claude'), @('key', 'Gemini'), @('key', 'Qwen'), @('chat', ''), @('claudeCode', ''), @('discord', ''))) {
    $pp2 = (Call 'SettingsWindow' 'Place' @([string]$w[0], [string]$w[1])).Result
    T "остров → настройки: строка «$($pp2[1])» и правда в разделе «$($pp2[0])»" $secA[$pp2[1]] $pp2[0]
}
# приветствие: пока значок у часов держит core.txt, своего значка нет — совет ведёт к «Выйти из kapsula.txt» в «Общем»
# (WelcomeWindow.SettingsTip)
$tipCore = (Call 'WelcomeWindow' 'SettingsTip' @($true)).Result
T 'приветствие: с core.txt — о значке у часов ни слова' ($tipCore.Contains('часов')) $false
T 'приветствие: с core.txt — выход в разделе «Общее»' ($tipCore.Contains('раздел «Общее»')) $true
T 'приветствие: строка «Выйти из kapsula.txt» и правда в «Общем»' $secA['Выйти из kapsula.txt'] 'Общее'
T 'приветствие: без core.txt — правый клик по значку у часов' ((Call 'WelcomeWindow' 'SettingsTip' @($false)).Result.Contains('правый клик по значку kapsula.txt возле часов')) $true

# ключи нейросетей: мягкая проверка вида ключа (SettingsWindow.KeyHint) — ключ сохраняется в любом случае
function KH($k, $svc, $pre) { (Call 'SettingsWindow' 'KeyHint' @([string]$k, [string]$svc, [string]$pre)).Result }
T 'ключ: Claude с «sk-ant-» — без предупреждения' (KH 'sk-ant-api03-abc' 'Claude' 'sk-ant-') ''
T 'ключ: пробелы по краям не мешают' (KH '  sk-ant-api03-abc  ' 'Claude' 'sk-ant-') ''
T 'ключ: в поле Claude — ключ Gemini' (KH 'AIzaSyB0' 'Claude' 'sk-ant-') 'Похоже, это не ключ Claude: такие начинаются с «sk-ant-».'
T 'ключ: Gemini с «AIza» — без предупреждения' (KH 'AIzaSyB0' 'Gemini' 'AIza') ''
T 'ключ: Gemini — регистр важен' (KH 'aizasyb0' 'Gemini' 'AIza') 'Похоже, это не ключ Gemini: такие начинаются с «AIza».'
T 'ключ: у Cider сверять не с чем' (KH 'abc123' 'Cider' '') ''
T 'ключ: пустое поле — без предупреждения' (KH '' 'Claude' 'sk-ant-') ''

$swA = $asm.GetType('Kapsula.SettingsWindow')
T 'диктор: у каждого цвета острова есть название' ($swA.GetField('SwatchNames', $bfS).GetValue($null).Length) ($swA.GetField('Palette', $bfS).GetValue($null).Length)

# Pressable: у простого Border в этой сборке нет посредника для диктора — у Pressable он есть, с ролью и именем
if ([Threading.Thread]::CurrentThread.GetApartmentState() -eq 'STA') {
    Add-Type -AssemblyName PresentationFramework
    $pb = [Activator]::CreateInstance($asm.GetType('Kapsula.Pressable'))
    $pb.Child = New-Object System.Windows.Controls.TextBlock -Property @{ Text = 'Сохранить' }
    $peer = [System.Windows.Automation.Peers.UIElementAutomationPeer]::CreatePeerForElement($pb)
    T 'диктор: кнопку видно' ($null -ne $peer) $true
    T 'диктор: имя кнопки — её надпись' $peer.GetName() 'Сохранить'
    T 'диктор: роль — кнопка' $peer.GetAutomationControlType() 'Button'
    T 'диктор: надпись не читается второй раз отдельным текстом' ($null -eq $peer.GetChildren()) $true
    [System.Windows.Automation.AutomationProperties]::SetName($pb, 'Автоскрытие')
    T 'диктор: своё имя важнее надписи' $peer.GetName() 'Автоскрытие'
    $swT = $asm.GetType('Kapsula.Switch')
    $script:swGot = $null
    $swOn = $swT.GetConstructors()[0].Invoke(@($true, [System.Windows.Media.Colors]::Orange, [System.Windows.Media.Colors]::Gray, [Action[bool]]{ param($v) $script:swGot = $v }))
    $swRoot = $swT.GetField('Root').GetValue($swOn)
    T 'диктор: включённый переключатель — «включено»' ([System.Windows.Automation.AutomationProperties]::GetItemStatus($swRoot)) 'включено'
    T 'клавиатура: Tab доходит до переключателя' $swRoot.Focusable $true
    T 'клавиатура: у переключателя видна рамка фокуса' ($null -ne $swRoot.FocusVisualStyle) $true
    # нажатию клавиши нужен источник ввода — невидимое окно без стиля WS_VISIBLE, 0×0, сразу закрывается
    $kSrc = New-Object System.Windows.Interop.HwndSource 0, 0, 0, 0, 0, 'kapsula-test', ([IntPtr]::Zero)
    try {
        $kd = New-Object System.Windows.Input.KeyEventArgs ([System.Windows.Input.Keyboard]::PrimaryDevice, $kSrc, 0, ([System.Windows.Input.Key]::Space))
        $kd.RoutedEvent = [System.Windows.UIElement]::KeyDownEvent
        $swRoot.RaiseEvent($kd)
        T 'клавиатура: пробел переключает' $script:swGot $false
        T 'диктор: после пробела — «выключено»' ([System.Windows.Automation.AutomationProperties]::GetItemStatus($swRoot)) 'выключено'
        $kd = New-Object System.Windows.Input.KeyEventArgs ([System.Windows.Input.Keyboard]::PrimaryDevice, $kSrc, 0, ([System.Windows.Input.Key]::Tab))
        $kd.RoutedEvent = [System.Windows.UIElement]::KeyDownEvent
        $swRoot.RaiseEvent($kd)
        T 'клавиатура: Tab переключатель не трогает' ([System.Windows.Automation.AutomationProperties]::GetItemStatus($swRoot)) 'выключено'
    } finally { $kSrc.Dispose() }
}

# --- «Монитор → Где активное окно» (Follow.cs): значение ключа «monitor», задержка перед переходом, когда остров спокоен
foreach ($c in @(@('active', -2), @('1', 1), @('0', 0), @('', -1), @('-2', -1), @('два', -1))) {
    T "монитор: ключ «$($c[0])» — $($c[1])" (Call 'IslandWindow' 'ParseMonitor' @($c[0])).Result $c[1]
}
T 'монитор: «Где активное окно» пишется словом' (Call 'IslandWindow' 'MonitorValue' @(-2)).Result 'active'
T 'монитор: номер пишется как раньше' (Call 'IslandWindow' 'MonitorValue' @(1)).Result '1'
T 'монитор: «active» туда и обратно' (Call 'IslandWindow' 'ParseMonitor' @((Call 'IslandWindow' 'MonitorValue' @(-2)).Result)).Result -2
T 'монитор: окно на другом мониторе секунду — переходит' (Call 'IslandWindow' 'FollowReady' @(0, 1, 1000, $true)).Result $true
T 'монитор: меньше секунды — ещё ждёт' (Call 'IslandWindow' 'FollowReady' @(0, 1, 400, $true)).Result $false
T 'монитор: тот же монитор — не переходит' (Call 'IslandWindow' 'FollowReady' @(1, 1, 5000, $true)).Result $false
T 'монитор: монитор окна не понять — не переходит' (Call 'IslandWindow' 'FollowReady' @(0, -1, 5000, $true)).Result $false
T 'монитор: остров не спокоен — не переходит' (Call 'IslandWindow' 'FollowReady' @(0, 1, 5000, $false)).Result $false
T 'монитор: свёрнутый и спокойный — можно' (Call 'IslandWindow' 'FollowCalm' @(0, $false, $false, $false)).Result $true
foreach ($c in @(@(1, 'мини-плеер'), @(2, 'панель'), @(3, 'карточка'), @(4, 'строка команд'), @(5, 'библиотека'))) {
    T "монитор: $($c[1]) — не переходит" (Call 'IslandWindow' 'FollowCalm' @($c[0], $false, $false, $false)).Result $false
}
T 'монитор: надпись в капсуле — не переходит' (Call 'IslandWindow' 'FollowCalm' @(0, $true, $false, $false)).Result $false
T 'монитор: курсор у кромки — не переходит' (Call 'IslandWindow' 'FollowCalm' @(0, $false, $true, $false)).Result $false
T 'монитор: остров тащат или идёт запись — не переходит' (Call 'IslandWindow' 'FollowCalm' @(0, $false, $false, $true)).Result $false
T 'монитор: курсор у верхней кромки' (Call 'IslandWindow' 'AtTopEdge' @([double]500, [double]12, [double]0, [double]0, [double]1920)).Result $true
T 'монитор: курсор ниже кромки' (Call 'IslandWindow' 'AtTopEdge' @([double]500, [double]300, [double]0, [double]0, [double]1920)).Result $false
T 'монитор: кромка другого монитора не в счёт' (Call 'IslandWindow' 'AtTopEdge' @([double]2000, [double]5, [double]0, [double]0, [double]1920)).Result $false
T 'монитор: кромка монитора справа' (Call 'IslandWindow' 'AtTopEdge' @([double]2000, [double]5, [double]1920, [double]0, [double]3840)).Result $true

# --- «Отправить → Полка kapsula.txt» (ShelfSend.cs): разбор аргументов, пути в сообщении WM_COPYDATA, надпись, метка окна
# и путь ярлыка. Настоящую папку «Отправить» проверки не трогают: путь ярлыка считается для выдуманной папки настроек
$ssT = $asm.GetType('Kapsula.ShelfSend')
$ssPaths = $ssT.GetMethod('Paths')
function SsPaths($a) { $r = $ssPaths.Invoke($null, @(, [string[]]$a)); if ($null -eq $r) { '<нет>' } else { $r -join ' | ' } }
T 'полка: пути из «Отправить»' (SsPaths @('C:\Users\a\Отчёт.pdf', 'D:\Фото\кот.png')) 'C:\Users\a\Отчёт.pdf | D:\Фото\кот.png'
T 'полка: сетевая папка' (SsPaths @('\\nas\share\файл.txt')) '\\nas\share\файл.txt'
T 'полка: повтор пути — один раз' (SsPaths @('C:\a.txt', 'c:\A.TXT')) 'C:\a.txt'
T 'полка: без аргументов — обычный запуск' (SsPaths @()) '<нет>'
T 'полка: перезапуск после обновления (--wait) — не пути' (SsPaths @('--wait')) '<нет>'
T 'полка: ключ среди путей — обычный запуск' (SsPaths @('C:\a.txt', '--capturable')) '<нет>'
T 'полка: неполный путь — обычный запуск' (SsPaths @('a.txt')) '<нет>'
T 'полка: путь от корня без диска — не годится' (SsPaths @('\a.txt')) '<нет>'
$ssList = [System.Collections.Generic.List[string]]::new()
$ssList.Add('C:\a b\1.txt'); $ssList.Add('D:\2.png')
$ssPacked = $ssT.GetMethod('Pack').Invoke($null, @(, $ssList.PSObject.BaseObject))   # список — прямо в Invoke: Call развернул бы его в object[]
T 'полка: пути туда и обратно' (($ssT.GetMethod('Unpack').Invoke($null, @($ssPacked))) -join ' | ') 'C:\a b\1.txt | D:\2.png'
T 'полка: в сообщении пустое, неполное и повторы — мимо' (($ssT.GetMethod('Unpack').Invoke($null, @("C:\a.txt`n`nrelative.txt`n--wait`nc:\A.txt"))) -join ' | ') 'C:\a.txt'
$ssOn = $ssT.GetMethod('OnShelf')   # список — прямо в Invoke, как и выше
T 'полка: тот же файл в другом регистре уже лежит' ($ssOn.Invoke($null, @($ssList.PSObject.BaseObject, 'c:\A B\1.TXT'))) $true
T 'полка: другого файла на полке нет' ($ssOn.Invoke($null, @($ssList.PSObject.BaseObject, 'C:\a b\2.txt'))) $false
$ssNb = [char]0xA0
T 'полка: надпись — 1 файл' (Call 'ShelfSend' 'Text' @(1, 1)).Result "На полке · 1${ssNb}файл"
T 'полка: надпись — 3 файла' (Call 'ShelfSend' 'Text' @(3, 3)).Result "На полке · 3${ssNb}файла"
T 'полка: надпись — 5 файлов, а не все присланные' (Call 'ShelfSend' 'Text' @(5, 7)).Result "На полке · 5${ssNb}файлов"
T 'полка: всё уже лежало на полке' (Call 'ShelfSend' 'Text' @(0, 2)).Result 'Уже на полке'
T 'полка: класть нечего — без надписи' ($null -eq (Call 'ShelfSend' 'Text' @(0, 0)).Result) $true
T 'полка: метка окна настоящей kapsula.txt' (Call 'ShelfSend' 'PropName' @('')).Result 'Kapsula.Shelf'
$ssP1 = (Call 'ShelfSend' 'PropName' @('C:\Temp\store1')).Result; $ssP2 = (Call 'ShelfSend' 'PropName' @('C:\Temp\store2')).Result
T 'полка: у проверочной копии своя метка' ($ssP1.StartsWith('Kapsula.Shelf.') -and $ssP1 -ne $ssP2) $true
T 'полка: метка не зависит от регистра и косой черты в конце' (Call 'ShelfSend' 'PropName' @('c:\temp\STORE1\')).Result $ssP1
T 'полка: ярлык проверочной копии — в её папке настроек' (Call 'ShelfSend' 'LinkPath' @((Call 'ShelfSend' 'LinkDir' @('C:\Temp\store1')).Result)).Result 'C:\Temp\store1\SendTo\Полка kapsula.txt.lnk'
# сообщение WM_COPYDATA (COPYDATASTRUCT на x64: dwData 0, cbData 8, lpData 16): своё узнаётся по метке, чужое — мимо
$ssStr = "C:\a.txt`nD:\b.png`nC:\a.txt"
$ssData = [Runtime.InteropServices.Marshal]::StringToHGlobalUni($ssStr)
$ssCds = [Runtime.InteropServices.Marshal]::AllocHGlobal(24)
try {
    [Runtime.InteropServices.Marshal]::WriteInt64($ssCds, 0, [long]$ssT.GetField('Magic').GetValue($null))
    [Runtime.InteropServices.Marshal]::WriteInt32($ssCds, 8, $ssStr.Length * 2)
    [Runtime.InteropServices.Marshal]::WriteIntPtr($ssCds, 16, $ssData)
    $r = Call 'ShelfSend' 'Read' @($ssCds, $null)
    T 'полка: своё сообщение узнаётся' $r.Result $true
    T 'полка: пути из сообщения, без повторов' ($r.Args[1] -join ' | ') 'C:\a.txt | D:\b.png'
    [Runtime.InteropServices.Marshal]::WriteInt32($ssCds, 8, 3)
    $r = Call 'ShelfSend' 'Read' @($ssCds, $null)
    T 'полка: испорченная длина — своё, но без путей' "$($r.Result) $($r.Args[1].Count)" 'True 0'
    [Runtime.InteropServices.Marshal]::WriteInt64($ssCds, 0, 12345)
    T 'полка: чужое сообщение — мимо' (Call 'ShelfSend' 'Read' @($ssCds, $null)).Result $false
} finally { [Runtime.InteropServices.Marshal]::FreeHGlobal($ssCds); [Runtime.InteropServices.Marshal]::FreeHGlobal($ssData) }

# README, «Что уходит в сеть»: там назван каждый адрес, к которому обращается код, — новый сетевой вызов без строки
# в README проваливает проверки. Не считаются: этот компьютер, примеры, пространства имён XML, внутренние адреса
# встроенного браузера и ссылки, которые открываются по клику в вашем браузере
$readme = Get-Content (Join-Path $here 'README.md') -Raw -Encoding UTF8
$netSec = [regex]::Match($readme, '(?s)## Что уходит в сеть(.*?)\n## ').Groups[1].Value
T 'README: раздел «Что уходит в сеть» найден' ($netSec.Length -gt 0) $true
$notNet = @('127.0.0.1', 'localhost', 'example.com', 'www.example.com', 'www.w3.org', 'www.microsoft.com', 'schemas.microsoft.com', 'probe.kapsula', 'camrx.kapsula',
    'www.google.com', 'aistudio.google.com', 'console.anthropic.com', 'vencord.dev', 'steambrew.app')
$netHosts = @{}
foreach ($f in Get-ChildItem (Join-Path $here 'src') -Filter *.cs) {
    $code = Get-Content $f.FullName -Raw -Encoding UTF8
    foreach ($mm in [regex]::Matches($code, 'https?://([A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+)')) { $netHosts[$mm.Groups[1].Value.ToLowerInvariant()] = $f.Name }
    foreach ($mm in [regex]::Matches($code, 'Host = "([a-z0-9-]+(?:\.[a-z0-9-]+)+)"')) { $netHosts[$mm.Groups[1].Value] = $f.Name }
}
$netMissing = @($netHosts.Keys | Where-Object { $notNet -notcontains $_ -and $netSec.IndexOf($_) -lt 0 } | Sort-Object | ForEach-Object { "$_ ($($netHosts[$_]))" })
T 'README: в «Что уходит в сеть» есть все адреса из кода' ($netMissing -join ', ') ''
T 'README: адреса из кода собраны' ($netHosts.Count -gt 15) $true

"`nПройдено: $script:pass, не пройдено: $script:fail"
# Код выхода — всегда явно: сборка релиза смотрит $LASTEXITCODE, а без exit он остаётся пустым и считается провалом
if ($script:fail -gt 0) { exit 1 } else { exit 0 }
