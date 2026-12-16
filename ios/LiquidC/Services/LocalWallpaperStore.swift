import SwiftUI
import UIKit

/// Gestiona el wallpaper vertical local en el iPhone para que cargue en 0 ms al abrir la app
/// sin consumir cuota de Firebase Storage.
@MainActor
final class LocalWallpaperStore: ObservableObject {
    @Published private(set) var customImage: UIImage?
    @Published var dimmingOpacity: Double = 0.78
    @Published var blurIntensity: Double = 0.78

    private let wallpaperURL: URL
    private let dimmingKey = "liquidc.wallpaper.dimming"
    private let blurKey = "liquidc.wallpaper.blur"

    init() {
        let docs = FileManager.default.urls(for: .documentDirectory, in: .userDomainMask).first!
        self.wallpaperURL = docs.appendingPathComponent("liquidc_ios_wallpaper.jpg")

        if UserDefaults.standard.object(forKey: dimmingKey) != nil {
            self.dimmingOpacity = min(max(UserDefaults.standard.double(forKey: dimmingKey), 0.10), 1.00)
        }
        if UserDefaults.standard.object(forKey: blurKey) != nil {
            self.blurIntensity = min(max(UserDefaults.standard.double(forKey: blurKey), 0.0), 1.0)
        }
        loadFromDisk()
    }

    func loadFromDisk() {
        guard FileManager.default.fileExists(atPath: wallpaperURL.path),
              let data = try? Data(contentsOf: wallpaperURL),
              let img = UIImage(data: data) else {
            customImage = nil
            return
        }
        customImage = img
    }

    func saveWallpaperData(_ data: Data) {
        guard let image = UIImage(data: data),
              let compressed = image.jpegData(compressionQuality: 0.88) else { return }
        try? compressed.write(to: wallpaperURL, options: .atomic)
        customImage = image
    }

    func updateDimming(_ value: Double) {
        dimmingOpacity = min(max(value, 0.10), 1.00)
        UserDefaults.standard.set(dimmingOpacity, forKey: dimmingKey)
    }

    func updateBlur(_ value: Double) {
        blurIntensity = min(max(value, 0.0), 1.0)
        UserDefaults.standard.set(blurIntensity, forKey: blurKey)
    }
}
