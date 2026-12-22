#!/bin/zsh
set -eu
cd "${0:A:h}"
wifi=$(/usr/sbin/networksetup -listallhardwareports | awk '/Hardware Port: Wi-Fi/{getline; print $2; exit}')
ip=$(/usr/sbin/ipconfig getifaddr "${wifi:-en0}" || true)
if [[ -z "$ip" ]]; then
    echo "Подключите Mac к Wi-Fi и повторите запуск."
    exit 1
fi
url="http://$ip:8080/"
if ! /usr/bin/curl --noproxy '*' --max-time 3 -fsS "${url}api/v1/info/host" | /usr/bin/grep -q 'contentInfos'; then
    echo "В SImulator выберите Кнопки → Веб-доступ, порт 8080. Укажите число игроков и запустите игру."
    exit 1
fi
echo "$url"
/usr/bin/swift - "$url" <<'SWIFT'
import CoreImage
import AppKit
let url = CommandLine.arguments[1]
let filter = CIFilter(name: "CIQRCodeGenerator")!
filter.setValue(Data(url.utf8), forKey: "inputMessage")
filter.setValue("M", forKey: "inputCorrectionLevel")
let code = filter.outputImage!
let background = CIImage(color: .white).cropped(to: code.extent.insetBy(dx: -5, dy: -5))
let image = code.composited(over: background).transformed(by: CGAffineTransform(scaleX: 12, y: 12))
let context = CIContext()
let detector = CIDetector(ofType: CIDetectorTypeQRCode, context: context)!
let result = detector.features(in: image).first as? CIQRCodeFeature
guard result?.messageString == url else { fatalError("Ошибка проверки QR-кода") }
try context.writePNGRepresentation(of: image, to: URL(fileURLWithPath: "Connect.png"), format: .RGBA8, colorSpace: CGColorSpaceCreateDeviceRGB())
SWIFT
/usr/bin/open -g Connect.png
