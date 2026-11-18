/** One SDK manager for Autodesk's Node SDK clients, with the SDK's own console logging off. */
import { Logger, LogLevel, SdkManagerBuilder, type SdkManager } from '@aps_sdk/autodesk-sdkmanager';

/**
 * The SDK logs every non-2xx answer as an ERROR on the console, including the 404 that `ensureBucket`
 * expects when it looks for the bucket. Our services turn SDK errors into their own messages instead.
 */
export function quietSdkManager(): SdkManager {
  return SdkManagerBuilder.create().addLogger(new Logger(LogLevel.ERROR, false)).build();
}
