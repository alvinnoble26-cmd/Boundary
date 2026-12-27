#import <UIKit/UIKit.h>

extern "C" void AscentImpact(int level)
{
    if (@available(iOS 10.0, *)) {
        UIImpactFeedbackStyle style = level > 1 ? UIImpactFeedbackStyleHeavy :
            level == 1 ? UIImpactFeedbackStyleMedium : UIImpactFeedbackStyleLight;
        UIImpactFeedbackGenerator *feedback = [[UIImpactFeedbackGenerator alloc] initWithStyle:style];
        [feedback impactOccurred];
#if !__has_feature(objc_arc)
        [feedback release];
#endif
    }
}
