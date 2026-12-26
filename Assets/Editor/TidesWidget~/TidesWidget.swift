// Last Tide's home-screen widget: the sky over the islands hour by hour, whether the day's bottle has washed up, and
// when the trading post restocks and the castaway is rested. It reads the report the game left in the app group
// (Game/Platform/Shorewatch.cs; keys as Core's ShoreReport) and never talks to the network.
import SwiftUI
import WidgetKit

struct Shore: Codable {
    var settled = false
    var hour0: Double = 0
    var bottleAt: Double = 0
    var offersEnd: Double = 0
    var energyFullAt: Double = 0
    var sky: [Int] = []
    var tide = ""

    static func load() -> Shore? {
        guard let text = UserDefaults(suiteName: "group.com.rushingtech.lasttide")?.string(forKey: "shore"),
              let data = text.data(using: .utf8) else { return nil }
        return try? JSONDecoder().decode(Shore.self, from: data)
    }

    /// The sky at a time: 0 fair, 1 rain, 2 storm; nil past the end of the forecast.
    func sky(at date: Date) -> Int? {
        let h = Int(floor((date.timeIntervalSince1970 - hour0) / 3600))
        return h >= 0 && h < sky.count ? sky[h] : nil
    }

    /// When the sky next turns after a time, and to what.
    func nextTurn(after date: Date) -> (Date, Int)? {
        guard let now = sky(at: date) else { return nil }
        var h = Int(floor((date.timeIntervalSince1970 - hour0) / 3600)) + 1
        while h < sky.count {
            if sky[h] != now { return (Date(timeIntervalSince1970: hour0 + Double(h) * 3600), sky[h]) }
            h += 1
        }
        return nil
    }
}

struct TideEntry: TimelineEntry {
    let date: Date
    let shore: Shore?
}

struct TideProvider: TimelineProvider {
    func placeholder(in context: Context) -> TideEntry { TideEntry(date: Date(), shore: nil) }

    func getSnapshot(in context: Context, completion: @escaping (TideEntry) -> Void) {
        completion(TideEntry(date: Date(), shore: Shore.load()))
    }

    func getTimeline(in context: Context, completion: @escaping (Timeline<TideEntry>) -> Void) {
        let shore = Shore.load()
        let now = Date()
        var dates = [now]
        if let s = shore, s.settled {
            // Redraw on every hour of the forecast, and at the moments something comes round.
            for h in 0..<s.sky.count {
                let d = Date(timeIntervalSince1970: s.hour0 + Double(h) * 3600)
                if d > now { dates.append(d) }
            }
            // Past the forecast's end the widget says so rather than hold the last hour's sky.
            dates.append(Date(timeIntervalSince1970: s.hour0 + Double(s.sky.count) * 3600))
            for t in [s.bottleAt, s.offersEnd, s.energyFullAt] where t > now.timeIntervalSince1970 {
                dates.append(Date(timeIntervalSince1970: t))
            }
        }
        completion(Timeline(entries: dates.sorted().map { TideEntry(date: $0, shore: shore) }, policy: .never))
    }
}

/// The widget's own few colours: deep sea, sand, lantern gold, storm red.
enum Paint {
    static let sand = Color(red: 0.96, green: 0.90, blue: 0.76)
    static let gold = Color(red: 1.00, green: 0.76, blue: 0.29)
    static let foam = Color(red: 0.56, green: 0.89, blue: 0.86)
    static let ember = Color(red: 1.00, green: 0.54, blue: 0.44)

    static func sea(_ sky: Int) -> [Color] {
        switch sky {
        case 1: return [Color(red: 0.20, green: 0.31, blue: 0.38), Color(red: 0.09, green: 0.16, blue: 0.22)]
        case 2: return [Color(red: 0.17, green: 0.18, blue: 0.26), Color(red: 0.06, green: 0.07, blue: 0.12)]
        default: return [Color(red: 0.07, green: 0.42, blue: 0.47), Color(red: 0.04, green: 0.20, blue: 0.27)]
        }
    }
}

func skyName(_ sky: Int) -> String { sky == 2 ? "Storm" : sky == 1 ? "Rain" : "Fair" }
func skySymbol(_ sky: Int) -> String { sky == 2 ? "cloud.bolt.rain.fill" : sky == 1 ? "cloud.rain.fill" : "sun.max.fill" }
func skyGift(_ sky: Int) -> String { sky == 2 ? "Double finds, raiders on edge" : sky == 1 ? "The fish are biting" : "Good sailing" }

func clock(_ date: Date) -> String {
    let f = DateFormatter()
    f.timeStyle = .short
    f.dateStyle = .none
    return f.string(from: date)
}

func weekday(_ date: Date) -> String {
    let f = DateFormatter()
    f.setLocalizedDateFormatFromTemplate("EEE j:mm")
    return f.string(from: date)
}

struct Fact: View {
    let symbol: String
    let text: String
    var tint = Paint.sand

    var body: some View {
        HStack(spacing: 6) {
            Image(systemName: symbol).font(.system(size: 12, weight: .semibold)).foregroundColor(tint).frame(width: 16)
            Text(text).font(.system(size: 13, weight: .medium)).foregroundColor(Paint.sand).lineLimit(1).minimumScaleFactor(0.8)
        }
    }
}

struct TideView: View {
    @Environment(\.widgetFamily) var family
    let entry: TideEntry

    var body: some View {
        content
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
            .tideBackground(LinearGradient(colors: Paint.sea(skyNow), startPoint: .top, endPoint: .bottom))
    }

    var skyNow: Int { entry.shore.flatMap { $0.settled ? $0.sky(at: entry.date) : nil } ?? 0 }

    @ViewBuilder var content: some View {
        if let s = entry.shore, s.settled {
            let stale = s.sky(at: entry.date) == nil
            VStack(alignment: .leading, spacing: 6) {
                HStack(alignment: .center, spacing: 8) {
                    Image(systemName: stale ? "sailboat.fill" : skySymbol(skyNow))
                        .font(.system(size: 24, weight: .semibold)).foregroundColor(skyNow == 2 ? Paint.ember : Paint.gold)
                    VStack(alignment: .leading, spacing: 0) {
                        Text(stale ? "Last Tide" : skyName(skyNow)).font(.system(size: 20, weight: .bold)).foregroundColor(.white)
                        Text(stale ? "The island is waiting" : skyGift(skyNow))
                            .font(.system(size: 11, weight: .medium)).foregroundColor(Paint.foam).lineLimit(1).minimumScaleFactor(0.7)
                    }
                }
                Spacer(minLength: 0)
                if !stale, let turn = s.nextTurn(after: entry.date) {
                    Fact(symbol: skySymbol(turn.1), text: "\(skyName(turn.1)) at \(clock(turn.0))", tint: turn.1 == 2 ? Paint.ember : Paint.foam)
                }
                let bottle = entry.date.timeIntervalSince1970 >= s.bottleAt
                Fact(symbol: "envelope.fill", text: bottle ? "A bottle has washed up" : "Next bottle at midnight", tint: bottle ? Paint.gold : Paint.sand)
                if family != .systemSmall {
                    let restock = Date(timeIntervalSince1970: s.offersEnd)
                    Fact(symbol: "shippingbox.fill", text: restock > entry.date ? "Trading post restocks \(Calendar.current.isDate(restock, inSameDayAs: entry.date) ? "at " + clock(restock) : weekday(restock))" : "The trading post has new stock",
                         tint: restock > entry.date ? Paint.sand : Paint.gold)
                    let rested = Date(timeIntervalSince1970: s.energyFullAt)
                    Fact(symbol: "bolt.fill", text: rested > entry.date ? "Rested at \(clock(rested))" : "Rested and ready", tint: rested > entry.date ? Paint.sand : Paint.gold)
                    if !s.tide.isEmpty { Fact(symbol: "water.waves", text: "\(s.tide) this week", tint: Paint.ember) }
                }
            }
        } else {
            VStack(alignment: .leading, spacing: 6) {
                Image(systemName: "sailboat.fill").font(.system(size: 24, weight: .semibold)).foregroundColor(Paint.gold)
                Text("Last Tide").font(.system(size: 20, weight: .bold)).foregroundColor(.white)
                Spacer(minLength: 0)
                Text("Settle your camp and the island's weather and tides show here.")
                    .font(.system(size: 13, weight: .medium)).foregroundColor(Paint.sand)
            }
        }
    }
}

extension View {
    /// iOS 17 wants the background handed over; older systems take padding and a plain background.
    @ViewBuilder func tideBackground<B: View>(_ background: B) -> some View {
        if #available(iOSApplicationExtension 17.0, *) {
            containerBackground(for: .widget) { background }
        } else {
            padding(14).background(background)
        }
    }
}

@main
struct TidesWidget: Widget {
    var body: some WidgetConfiguration {
        StaticConfiguration(kind: "com.rushingtech.lasttide.tides", provider: TideProvider()) { entry in
            TideView(entry: entry)
        }
        .configurationDisplayName("Island Watch")
        .description("The sky over the islands, the day's bottle and the trading post.")
        .supportedFamilies([.systemSmall, .systemMedium])
    }
}
