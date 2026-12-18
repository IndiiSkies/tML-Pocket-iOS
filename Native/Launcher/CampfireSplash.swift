import SwiftUI
import UIKit

// The original Pocket strip: eight 64 × 56 frames over 960 ms.
// UIKit owns playback independently of managed startup.
private struct CampfireSprite: UIViewRepresentable {
    let playing: Bool
    private static let frames: [CGImage] = {
        guard let strip = UIImage(named: "Assets/PocketLauncher/launch-campfire.png")?.cgImage,
              strip.width == 512, strip.height == 56 else { return [] }
        return (0..<8).compactMap { strip.cropping(to: CGRect(x: $0 * 64, y: 0, width: 64, height: 56)) }
    }()

    func makeUIView(context: Context) -> PocketArtworkView {
        let view = PocketArtworkView()
        view.backgroundColor = .clear
        view.isAccessibilityElement = false

        return view
    }

    func updateUIView(_ view: PocketArtworkView, context: Context) {
        view.configure(frames:Self.frames,delays:Array(repeating:0.12,count:Self.frames.count),identifier:"campfire",playing:playing,pixelated:true)
    }

    static func dismantleUIView(_ view: PocketArtworkView, coordinator: ()) {
        view.imageView.stopAnimating()
    }
}

struct CampfireSplash: View {
    @Environment(\.launcherText) private var launcherText
    let profile: String
    let message: String
    let motion: Bool
    @AppStorage("PocketLauncher.mediaRevision") private var mediaRevision=""
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        GeometryReader { bounds in
            let compact = bounds.size.height < 420
            let emblemSize = min(145, max(64, bounds.size.height * 0.25))
            VStack(spacing: compact ? 8 : 12) {
                HStack(spacing: 8) {
                    Text("tModLoader").font(.system(size: 12))
                    Text(launcherText("Mobile")).font(.system(size: 10)).foregroundStyle(Color(red: 0.39, green: 0.46, blue: 0.49))
                    Spacer(minLength: 12)
                    if !profile.isEmpty { Text(profile).font(.system(size: 10)).lineLimit(1)
                        .padding(.horizontal, 9).padding(.vertical, 4)
                        .overlay(Capsule().stroke(.white.opacity(0.08), lineWidth: 1)) }
                }.foregroundStyle(Color(red: 0.67, green: 0.71, blue: 0.75))
                Spacer(minLength: 0)
                VStack(spacing: compact ? 6 : 12) {
                    Group {
                        if PocketAppearanceMedia.present("animation") {PocketAnimatedArtwork(playing:motion && !reduceMotion)}
                        else {CampfireSprite(playing: motion && !reduceMotion)}
                    }.id(mediaRevision)
                        .frame(width: emblemSize, height: emblemSize)
                        .accessibilityHidden(true)
                    Text(launcherText("Getting ready"))
                        .font(.system(size: compact ? 18 : 25, weight: .medium)).tracking(0.6)
                        .foregroundStyle(Color(red: 0.90, green: 0.93, blue: 0.87))
                    Text(launcherText("Your world will be ready shortly."))
                        .font(.system(size: 12)).foregroundStyle(Color(red: 0.49, green: 0.56, blue: 0.56))
                }
                Spacer(minLength: 0)
                VStack(spacing: 8) {
                    ProgressView().controlSize(.small).tint(Color(red: 0.73, green: 0.84, blue: 0.63))
                    Text(message).font(.system(size: 13)).multilineTextAlignment(.center)
                        .foregroundStyle(Color(red: 0.73, green: 0.78, blue: 0.75))
                    Text(launcherText("Your mods, characters, and worlds are preserved"))
                        .font(.system(size: 10)).foregroundStyle(Color(red: 0.42, green: 0.51, blue: 0.52))
                }.padding(.bottom, compact ? 0 : 16).accessibilityAddTraits(.updatesFrequently)
                HStack {
                    HStack(spacing: 7) {
                        Circle().fill(Color(red: 0.60, green: 0.74, blue: 0.54)).frame(width: 4, height: 4)
                        Text(launcherText("Preparing game"))
                    }
                    Spacer()
                    Text(launcherText("Diagnostics available in launcher"))
                }.font(.system(size: 11)).foregroundStyle(Color(red: 0.41, green: 0.51, blue: 0.51))
            }
            .padding(.horizontal, 22).padding(.vertical, 12)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .background {
            ZStack {
                LinearGradient(colors: [Color(red: 0.075, green: 0.11, blue: 0.14), Color(red: 0.047, green: 0.078, blue: 0.098), Color(red: 0.071, green: 0.11, blue: 0.106)], startPoint: .topLeading, endPoint: .bottomTrailing)
                RadialGradient(colors: [Color.green.opacity(0.025), .clear], center: UnitPoint(x: 0.5, y: 0.38), startRadius: 0, endRadius: 350)
            }.ignoresSafeArea()
        }
        .accessibilityElement(children: .contain)
        .accessibilityAddTraits(.isModal)
        .accessibilityIdentifier("launch.campfireSplash")
    }
}
