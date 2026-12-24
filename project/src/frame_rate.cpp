// The game was tuned for the 30 frames a second of the console, and some of its code counts frames instead of time.
// Here it runs at 60 and more, so those parts would run twice as fast, or stop working. Each fix below is on its own:
// one whose functions were not found on this disc is not compiled in (see tools/match_functions.py).
//
// The list of these places and the way to correct each of them come from LibertyRecomp
// (https://github.com/OZORDI/LibertyRecomp, GPL-3.0), which follows FusionFix.

#include <rex/ppc/hook.h>

#include <algorithm>
#include <bit>
#include <chrono>
#include <mutex>
#include <unordered_map>

#include "generated/addresses.h"
#include "generated/default/liberty_pch.h"

#if defined(LIBERTY_DATA_TimeStep)

namespace {

constexpr float kConsoleFrame = 1.0f / 30.0f;

float LoadFloat(u8* base, u32 address) {
  return std::bit_cast<float>(static_cast<u32>(REX_LOAD_U32(address)));
}

void StoreFloat(u8* base, u32 address, float value) {
  REX_STORE_U32(address, std::bit_cast<u32>(value));
}

// The game time of this frame in seconds. It is 0 while the game is paused.
float TimeStep(u8* base) {
  return LoadFloat(base, LIBERTY_DATA_TimeStep);
}

// The share of a console frame that this frame takes: 0.5 at 60 frames a second.
float FrameShare(u8* base) {
  return TimeStep(base) / kConsoleFrame;
}

// Lets something that belongs to a game object happen 30 times a second at most.
class ConsoleRate {
 public:
  bool Due(u32 object, float time_step) {
    const std::scoped_lock lock(mutex_);
    float& waited = waited_[object];
    waited += time_step;
    if (waited < kConsoleFrame * 0.98f) return false;
    waited = std::clamp(waited - kConsoleFrame, 0.0f, kConsoleFrame * 0.5f);
    return true;
  }

 private:
  std::mutex mutex_;
  std::unordered_map<u32, float> waited_;
};

// A frame counter that runs at the rate of the console.
u32 ConsoleFrame() {
  static const auto start = std::chrono::steady_clock::now();
  const std::chrono::duration<double> passed = std::chrono::steady_clock::now() - start;
  return static_cast<u32>(static_cast<u64>(passed.count() * 30.0));
}

template <typename T>
class Restore {
 public:
  Restore(T& place, T value) : place_(place), before_(place) { place = value; }
  ~Restore() { place_ = before_; }
  Restore(const Restore&) = delete;
  Restore& operator=(const Restore&) = delete;

 private:
  T& place_;
  T before_;
};

}  // namespace

// A drunk driver pulls the wheel to one side by a fixed amount in each frame.
[[maybe_unused]] static void WithScaledSteeringBias(PPCContext& __restrict ctx, u8* base, PPCFunc* original) {
  const u32 bias = ctx.r3.u32 + 4212;
  const u32 before = REX_LOAD_U32(bias);
  StoreFloat(base, bias, std::bit_cast<float>(before) * FrameShare(base));
  original(ctx, base);
  REX_STORE_U32(bias, before);
}

#if defined(LIBERTY_FN_CarControls)
REX_EXTERN(LIBERTY_ORIGINAL_CarControls);
REX_HOOK_RAW(LIBERTY_FN_CarControls) {
  WithScaledSteeringBias(ctx, base, LIBERTY_ORIGINAL_CarControls);
}
#endif

#if defined(LIBERTY_FN_BikeControls)
REX_EXTERN(LIBERTY_ORIGINAL_BikeControls);
REX_HOOK_RAW(LIBERTY_FN_BikeControls) {
  WithScaledSteeringBias(ctx, base, LIBERTY_ORIGINAL_BikeControls);
}
#endif

// A pedestrian that does not get on for a number of frames looks for another way: with twice the frames it gives up
// twice as early.
#if defined(LIBERTY_FN_PedStuckCounter)
REX_EXTERN(LIBERTY_ORIGINAL_PedStuckCounter);
REX_HOOK_RAW(LIBERTY_FN_PedStuckCounter) {
  static ConsoleRate rate;
  if (rate.Due(ctx.r3.u32, TimeStep(base))) LIBERTY_ORIGINAL_PedStuckCounter(ctx, base);
}
#endif

// The camera behind a vehicle swings out with the handbrake by an amount per frame.
#if defined(LIBERTY_FN_HandbrakeSwing)
REX_EXTERN(LIBERTY_ORIGINAL_HandbrakeSwing);
REX_HOOK_RAW(LIBERTY_FN_HandbrakeSwing) {
  LIBERTY_ORIGINAL_HandbrakeSwing(ctx, base);
  ctx.f1.f64 = static_cast<float>(ctx.f1.f64) * FrameShare(base);
}
#endif

// The wash of a helicopter and the hull of a boat push the water by an amount per frame.
#if defined(LIBERTY_FN_WaterAdd)
REX_EXTERN(LIBERTY_ORIGINAL_WaterAdd);
REX_HOOK_RAW(LIBERTY_FN_WaterAdd) {
  ctx.f1.f64 = static_cast<float>(ctx.f1.f64) * FrameShare(base);
  LIBERTY_ORIGINAL_WaterAdd(ctx, base);
}
#endif

#if defined(LIBERTY_FN_WaterBlend)
REX_EXTERN(LIBERTY_ORIGINAL_WaterBlend);
REX_HOOK_RAW(LIBERTY_FN_WaterBlend) {
  ctx.f2.f64 = static_cast<float>(ctx.f2.f64) * FrameShare(base);
  LIBERTY_ORIGINAL_WaterBlend(ctx, base);
}
#endif

// The stages before and after a physics step lose precision with very short steps.
#if defined(LIBERTY_FN_PhysicsStep) && defined(LIBERTY_FN_PhysicsPre) && defined(LIBERTY_FN_PhysicsPost)
static thread_local bool t_in_physics = false;

static void KeepStepLongEnough(PPCContext& ctx) {
  if (t_in_physics) ctx.f1.f64 = std::max(static_cast<float>(ctx.f1.f64), 1.0f / 150.0f);
}

REX_EXTERN(LIBERTY_ORIGINAL_PhysicsStep);
REX_HOOK_RAW(LIBERTY_FN_PhysicsStep) {
  const Restore in_physics(t_in_physics, true);
  LIBERTY_ORIGINAL_PhysicsStep(ctx, base);
}

REX_EXTERN(LIBERTY_ORIGINAL_PhysicsPre);
REX_HOOK_RAW(LIBERTY_FN_PhysicsPre) {
  KeepStepLongEnough(ctx);
  LIBERTY_ORIGINAL_PhysicsPre(ctx, base);
}

REX_EXTERN(LIBERTY_ORIGINAL_PhysicsPost);
REX_HOOK_RAW(LIBERTY_FN_PhysicsPost) {
  KeepStepLongEnough(ctx);
  LIBERTY_ORIGINAL_PhysicsPost(ctx, base);
}
#endif

// Before a ladder, the character turns until the angle is within a limit. In shorter frames the turn stops before the
// limit of this call and the character stays at the ladder. 0.1 is the limit that the step after this one uses.
#if defined(LIBERTY_FN_AchieveHeading) && defined(LIBERTY_RETURN_LadderHeading)
REX_EXTERN(LIBERTY_ORIGINAL_AchieveHeading);
REX_HOOK_RAW(LIBERTY_FN_AchieveHeading) {
  if (static_cast<u32>(ctx.lr) == LIBERTY_RETURN_LadderHeading) ctx.f3.f64 = 0.1f;
  LIBERTY_ORIGINAL_AchieveHeading(ctx, base);
}
#endif

// The lights of a helicopter are lit in one frame out of 32, each at its own point.
#if defined(LIBERTY_FN_LightFixed) && defined(LIBERTY_FN_LightRotating) && defined(LIBERTY_RETURN_HeliLight65)
static void BlinkAtConsoleRate(PPCContext& ctx, u8* base) {
  u32 point;
  switch (static_cast<u32>(ctx.lr)) {
    case LIBERTY_RETURN_HeliLight65: point = 0; break;
    case LIBERTY_RETURN_HeliLight66: point = 20; break;
    case LIBERTY_RETURN_HeliLight67: point = 17; break;
    case LIBERTY_RETURN_HeliLight68: point = 8; break;
    default: return;
  }
  const u32 model = REX_LOAD_U16(ctx.r3.u32 + 44);
  ctx.r5.u64 = ((ConsoleFrame() + model) & 31) == point;
}

REX_EXTERN(LIBERTY_ORIGINAL_LightFixed);
REX_HOOK_RAW(LIBERTY_FN_LightFixed) {
  BlinkAtConsoleRate(ctx, base);
  LIBERTY_ORIGINAL_LightFixed(ctx, base);
}

REX_EXTERN(LIBERTY_ORIGINAL_LightRotating);
REX_HOOK_RAW(LIBERTY_FN_LightRotating) {
  BlinkAtConsoleRate(ctx, base);
  LIBERTY_ORIGINAL_LightRotating(ctx, base);
}
#endif

// The mark of a police vehicle on the radar turns by 21 degrees per frame.
#if defined(LIBERTY_FN_BlipRotation) && defined(LIBERTY_RETURN_PoliceBlip)
REX_EXTERN(LIBERTY_ORIGINAL_BlipRotation);
REX_HOOK_RAW(LIBERTY_FN_BlipRotation) {
  if (static_cast<u32>(ctx.lr) == LIBERTY_RETURN_PoliceBlip) {
    ctx.f1.f64 = static_cast<float>(ConsoleFrame() * 21 % 360) * (3.14159265f / 180.0f);
  }
  LIBERTY_ORIGINAL_BlipRotation(ctx, base);
}
#endif

// The camera in the hand: each frame changes the speed of the shake at random, and at times gives it a push. The number
// of frames between the pushes is multiplied by the frame time as a whole number, which is 0 above 30 frames a second,
// so the pushes are missing. Here both happen at the console rate, while the movement itself stays smooth.
#if defined(LIBERTY_FN_HandShaker) && defined(LIBERTY_FN_RandomInRange)
static thread_local i32 t_push_range = 0;

REX_EXTERN(LIBERTY_ORIGINAL_RandomInRange);
REX_HOOK_RAW(LIBERTY_FN_RandomInRange) {
  if (t_push_range != 0) ctx.r4.s64 = t_push_range;
  LIBERTY_ORIGINAL_RandomInRange(ctx, base);
}

REX_EXTERN(LIBERTY_ORIGINAL_HandShaker);
REX_HOOK_RAW(LIBERTY_FN_HandShaker) {
  static ConsoleRate rate;
  constexpr u32 kNoise = 96, kFramesBetweenPushes = 152;
  const u32 shaker = ctx.r3.u32;
  if (rate.Due(shaker, TimeStep(base))) {
    const Restore range(t_push_range, std::max(1, static_cast<i32>(LoadFloat(base, shaker + kFramesBetweenPushes))));
    LIBERTY_ORIGINAL_HandShaker(ctx, base);
    return;
  }
  u32 noise[3];
  for (u32 i = 0; i < 3; ++i) {
    noise[i] = REX_LOAD_U32(shaker + kNoise + 4 * i);
    REX_STORE_U32(shaker + kNoise + 4 * i, 0);
  }
  {
    const Restore range(t_push_range, i32{1});  // from 1 to 1: no push
    LIBERTY_ORIGINAL_HandShaker(ctx, base);
  }
  for (u32 i = 0; i < 3; ++i) REX_STORE_U32(shaker + kNoise + 4 * i, noise[i]);
}
#endif

#endif  // LIBERTY_DATA_TimeStep
