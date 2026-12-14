// Last Tide: Sign in with Google on iPhone and iPad (GoogleSignIn.cs). Google's page opens in
// ASWebAuthenticationSession, the system's secure sign-in window. The game asks for the answer every frame:
// "" while the window is up, then the address Google sent it back to, "!cancelled" or "!failed" (each read once).
#import <AuthenticationServices/AuthenticationServices.h>
#import <UIKit/UIKit.h>

extern "C" UIViewController* UnityGetGLViewController();

@interface LTShoreAnchor : NSObject <ASWebAuthenticationPresentationContextProviding>
@end

@implementation LTShoreAnchor
- (ASPresentationAnchor)presentationAnchorForWebAuthenticationSession:(ASWebAuthenticationSession*)session
{
    UIWindow* window = UnityGetGLViewController().view.window;
    return window != nil ? window : [[UIWindow alloc] init];
}
@end

static ASWebAuthenticationSession* ltShoreSession;
static LTShoreAnchor* ltShoreAnchor;
static NSString* ltShoreAnswer = @"";

extern "C" bool LTGoogleShoreOpen(const char* page, const char* scheme)
{
    NSURL* address = [NSURL URLWithString:[NSString stringWithUTF8String:page]];
    if (address == nil) return false;
    [ltShoreSession cancel];          // an older window never answers for this one
    ltShoreSession = nil;
    ltShoreAnswer = @"";
    __block ASWebAuthenticationSession* thisOne = nil;
    thisOne = [[ASWebAuthenticationSession alloc] initWithURL:address
                                            callbackURLScheme:[NSString stringWithUTF8String:scheme]
                                            completionHandler:^(NSURL* back, NSError* error) {
        dispatch_async(dispatch_get_main_queue(), ^{
            if (thisOne == ltShoreSession)
            {
                if (back) ltShoreAnswer = back.absoluteString;
                else ltShoreAnswer = error.code == ASWebAuthenticationSessionErrorCodeCanceledLogin ? @"!cancelled" : @"!failed";
                ltShoreSession = nil;
            }
            thisOne = nil;
        });
    }];
    if (ltShoreAnchor == nil) ltShoreAnchor = [LTShoreAnchor new];
    thisOne.presentationContextProvider = ltShoreAnchor;
    ltShoreSession = thisOne;
    if (![thisOne start]) { ltShoreSession = nil; thisOne = nil; return false; }
    return true;
}

// The game gave up or signed out: the window closes and anything it says later is ignored.
extern "C" void LTGoogleShoreClose()
{
    ASWebAuthenticationSession* gone = ltShoreSession;
    ltShoreSession = nil;
    ltShoreAnswer = @"";
    [gone cancel];
}

// Unity frees the returned copy.
extern "C" char* LTGoogleShoreAnswer()
{
    const char* now = ltShoreAnswer.UTF8String;
    char* copy = strdup(now != NULL ? now : "");
    if (ltShoreAnswer.length > 0) ltShoreAnswer = @"";
    return copy;
}
