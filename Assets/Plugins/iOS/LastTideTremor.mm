// Last Tide's feel in the hand (Game/Platform/Tremor.cs): 0 brush, 1 thud, 2 jolt, 3 cheer, 4 snag.
#import <UIKit/UIKit.h>

extern "C" void LTTremor(int weight)
{
    dispatch_async(dispatch_get_main_queue(), ^{
        static UIImpactFeedbackGenerator *soft, *rigid, *heavy;
        static UINotificationFeedbackGenerator *news;
        static dispatch_once_t once;
        dispatch_once(&once, ^{
            soft = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleSoft];
            rigid = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleRigid];
            heavy = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleHeavy];
            news = [[UINotificationFeedbackGenerator alloc] init];
        });
        switch (weight) {
            case 0: [soft impactOccurredWithIntensity:0.6]; break;
            case 1: [rigid impactOccurred]; break;
            case 2: [heavy impactOccurred]; break;
            case 3: [news notificationOccurred:UINotificationFeedbackTypeSuccess]; break;
            default: [news notificationOccurred:UINotificationFeedbackTypeWarning]; break;
        }
    });
}
