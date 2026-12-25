import AppKit
import CoreGraphics

// Отслеживаем только окна экземпляра из проверяемого архива. Размер экрана
// на виртуальных Mac меняется, в том числе во время загрузки рабочего стола.
let url = URL(fileURLWithPath: CommandLine.arguments[1]).resolvingSymlinksInPath()
let bundle = Bundle(url: url)!
let end = Date().addingTimeInterval(60)
var reported = Set<String>()
while Date() < end {
    let instances = NSRunningApplication.runningApplications(withBundleIdentifier: bundle.bundleIdentifier!)
    let windows = CGWindowListCopyWindowInfo([.optionAll, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
    for app in instances {
        guard let actual = app.bundleURL?.resolvingSymlinksInPath() else { continue }
        let info = "Spektr pid=\(app.processIdentifier) path=\(actual.path)"
        if reported.insert(info).inserted { print(info) }
        guard actual.standardizedFileURL.path == url.standardizedFileURL.path else { continue }
        for window in windows {
            guard let pid = window[kCGWindowOwnerPID as String] as? Int32,
                  pid == app.processIdentifier,
                  let bounds = window[kCGWindowBounds as String] as? [String: Any],
                  let width = bounds["Width"] as? Double, let height = bounds["Height"] as? Double else { continue }
            let visible = window[kCGWindowIsOnscreen as String] as? Bool ?? false
            let state = "Window \(Int(width)) × \(Int(height)), visible=\(visible)"
            if reported.insert(state).inserted { print(state) }
            guard visible, width >= 340, height >= 530 else { continue }
            print("Spektr opened a \(Int(width)) × \(Int(height)) window on macOS.")
            app.terminate()
            exit(0)
        }
    }
    Thread.sleep(forTimeInterval: 0.5)
}
print("Spektr did not show its main window within 60 seconds.")
exit(1)
