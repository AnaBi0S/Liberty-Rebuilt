// Hooks that the game needs to run without a network.

#include <rex/ppc/hook.h>

#include "generated/addresses.h"
#include "generated/default/liberty_pch.h"

// There is no Xbox Live here. The SDK reports a profile that is signed in to Live, so the game asks Live for its
// leaderboards and reads answers that nobody wrote. With a profile that is signed in on the console only, the game
// takes the same paths as on a console without a network.
namespace {
constexpr u32 kNotSignedIn = 0;
constexpr u32 kSignedInLocally = 1;
constexpr u32 kErrorFunctionFailed = 1627;

u32 LocalSigninState(u32 user_index) {
  return user_index == 0 ? kSignedInLocally : kNotSignedIn;
}
}  // namespace

REX_EXPORT(__imp__XamUserGetSigninState, LocalSigninState)

// XUserReadStats. The SDK answers "done" and leaves the result buffer as it was: fail instead, as Live does when it
// cannot be reached.
#if defined(LIBERTY_FN_ReadStats)
REX_HOOK_RAW(LIBERTY_FN_ReadStats) {
  ctx.r3.u64 = kErrorFunctionFailed;
}
#endif

// XUserGetSigninInfo carries the same state.
#if defined(LIBERTY_FN_SigninInfo)
REX_EXTERN(LIBERTY_ORIGINAL_SigninInfo);
REX_HOOK_RAW(LIBERTY_FN_SigninInfo) {
  const u32 info = ctx.r5.u32;
  LIBERTY_ORIGINAL_SigninInfo(ctx, base);
  if (ctx.r3.u32 == 0 && info != 0) REX_STORE_U32(info + 12, kSignedInLocally);
}
#endif
