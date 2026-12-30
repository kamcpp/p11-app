// The Match's sound on iOS even in Silent Mode (kam), beside the User's own music, never in its place.
#import <AVFoundation/AVFoundation.h>

extern "C" int p11_audio_playback(void)
{
    NSError *error = nil;
    AVAudioSession *session = [AVAudioSession sharedInstance];
    BOOL set = [session setCategory:AVAudioSessionCategoryPlayback withOptions:AVAudioSessionCategoryOptionMixWithOthers error:&error];
    if (set) set = [session setActive:YES error:&error];
    return set ? 0 : (int)(error != nil ? error.code : -1);
}
