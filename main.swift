import AppKit

if CommandLine.arguments.contains("--selftest") {
    selfTest()
} else {
    let app = NSApplication.shared, delegate = App(cat: try Cat(scripts: Bundle.main.resourceURL!))
    app.delegate = delegate
    app.setActivationPolicy(.accessory)
    app.run()
}
