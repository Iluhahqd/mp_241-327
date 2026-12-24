import AppKit
import CoreGraphics

// LaunchServices запускает экземпляр из распакованного архива. Ждём появления
// его главного окна, без доступа к содержимому экрана или управления мышью.
let url = URL(fileURLWithPath: CommandLine.arguments[1]).resolvingSymlinksInPath()
let bundle = Bundle(url: url)!
let end = Date().addingTimeInterval(40)
while Date() < end {
    let instances = NSRunningApplication.runningApplications(withBundleIdentifier: bundle.bundleIdentifier!)
    if let app = instances.first(where: { $0.bundleURL?.resolvingSymlinksInPath().path == url.path }),
       let windows = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements],
                                              kCGNullWindowID) as? [[String: Any]] {
        for window in windows {
            guard let pid = window[kCGWindowOwnerPID as String] as? Int32,
                  pid == app.processIdentifier,
                  let bounds = window[kCGWindowBounds as String] as? [String: Any],
                  let width = bounds["Width"] as? Double, width >= 900,
                  let height = bounds["Height"] as? Double, height >= 560 else { continue }
            print("AutoPulse opened a \(Int(width)) × \(Int(height)) window on macOS.")
            app.terminate()
            exit(0)
        }
    }
    Thread.sleep(forTimeInterval: 0.5)
}
print("AutoPulse did not show its main window within 40 seconds.")
exit(1)
