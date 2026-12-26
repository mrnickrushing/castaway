// The home-screen widget's news (Game/Platform/Shorewatch.cs): the game leaves a small JSON report in the app group's
// defaults and asks WidgetKit to redraw. WidgetCenter has no Objective-C face, hence Swift.
import Foundation
import WidgetKit

@_cdecl("LTShorewatchPost")
public func LTShorewatchPost(_ json: UnsafePointer<CChar>?) {
    guard let json = json else { return }
    UserDefaults(suiteName: "group.com.rushingtech.lasttide")?.set(String(cString: json), forKey: "shore")
    WidgetCenter.shared.reloadAllTimelines()
}
