// Settings > Tell a friend (Game/Platform/Bottle.cs): the system share sheet with one line of text and the store link.
#import <UIKit/UIKit.h>

extern "C" UIViewController *UnityGetGLViewController(void);   // UnityInterface.h (C linkage)

extern "C" void LTBottleThrow(const char *text)
{
    NSString *line = text ? [NSString stringWithUTF8String:text] : @"";
    dispatch_async(dispatch_get_main_queue(), ^{
        UIViewController *host = UnityGetGLViewController();
        if (!host || host.presentedViewController) return;
        UIActivityViewController *sheet = [[UIActivityViewController alloc] initWithActivityItems:@[line] applicationActivities:nil];
        // iPad: the sheet is a popover and needs somewhere to point.
        sheet.popoverPresentationController.sourceView = host.view;
        sheet.popoverPresentationController.sourceRect = CGRectMake(CGRectGetMidX(host.view.bounds), CGRectGetMidY(host.view.bounds), 1, 1);
        sheet.popoverPresentationController.permittedArrowDirections = 0;
        [host presentViewController:sheet animated:YES completion:nil];
    });
}
