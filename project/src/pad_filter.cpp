// Steam, with its desktop layout, and similar programs turn a gamepad into a keyboard and a mouse: the left stick
// becomes the arrow keys, the right stick the mouse. The game reads the gamepad itself, so each movement would arrive
// twice, and the arrow keys are the D-pad here: walking takes out the phone, steering changes the radio station.
//
// While a gamepad is connected, this filter drops the keys and the mouse input that a program sent. A real keyboard and
// a real mouse keep working beside the gamepad.

#include "pad_filter.h"

#include <SDL3/SDL_events.h>
#include <SDL3/SDL_gamepad.h>
#include <SDL3/SDL_timer.h>

#include <atomic>
#include <cstdlib>

#if defined(_WIN32)
#include <windows.h>
#endif

#include <rex/logging/log_category.h>

namespace {

enum class Source { kHardware, kProgram, kUnknown };

// Valid while Windows delivers the message, which is when SDL calls the filter. SDL reads a locked mouse on a thread of
// its own without messages, and the source is unknown there.
Source CurrentSource() {
#if defined(_WIN32)
  INPUT_MESSAGE_SOURCE source = {};
  if (!GetCurrentInputMessageSource(&source)) return Source::kUnknown;
  if (source.originId == IMO_INJECTED) return Source::kProgram;
  if (source.originId == IMO_HARDWARE) return Source::kHardware;
#endif
  return Source::kUnknown;
}

// The state comes from the events alone. A call into the gamepad functions of SDL from here could deadlock: another
// thread may hold the gamepad lock while it waits for the lock that SDL holds around this filter.
std::atomic<int> g_pads{0};
std::atomic<Sint16> g_axes[SDL_GAMEPAD_AXIS_COUNT];
std::atomic<Uint64> g_last_used{0};

constexpr int kAxisInUse = 4000;
constexpr Uint64 kStillInUseMs = 250;

bool PadInUse() {
  for (const auto& axis : g_axes) {
    if (std::abs(static_cast<int>(axis.load(std::memory_order_relaxed))) > kAxisInUse) return true;
  }
  const Uint64 last = g_last_used.load(std::memory_order_relaxed);
  return last != 0 && SDL_GetTicks() - last < kStillInUseMs;
}

void NoteDropped() {
  static std::atomic<bool> noted{false};
  if (!noted.exchange(true)) {
    REXLOG_WARN("A program such as Steam sends keys or mouse input for the gamepad. The game ignores them.");
  }
}

bool SDLCALL Filter(void*, SDL_Event* event) {
  switch (event->type) {
    case SDL_EVENT_GAMEPAD_ADDED:
      ++g_pads;
      return true;
    case SDL_EVENT_GAMEPAD_REMOVED:
      if (--g_pads < 0) g_pads = 0;
      for (auto& axis : g_axes) axis = 0;
      return true;
    case SDL_EVENT_GAMEPAD_AXIS_MOTION:
      if (event->gaxis.axis < SDL_GAMEPAD_AXIS_COUNT) {
        if (std::abs(static_cast<int>(g_axes[event->gaxis.axis].exchange(event->gaxis.value))) > kAxisInUse) {
          g_last_used = SDL_GetTicks();
        }
      }
      return true;
    case SDL_EVENT_GAMEPAD_BUTTON_DOWN:
    case SDL_EVENT_GAMEPAD_BUTTON_UP:
      g_last_used = SDL_GetTicks();
      return true;

    // A release always passes, so that no key stays down.
    case SDL_EVENT_KEY_DOWN:
    case SDL_EVENT_TEXT_INPUT:
      if (g_pads.load() == 0 || CurrentSource() != Source::kProgram) return true;
      NoteDropped();
      return false;
    case SDL_EVENT_MOUSE_MOTION:
    case SDL_EVENT_MOUSE_BUTTON_DOWN:
    case SDL_EVENT_MOUSE_WHEEL: {
      if (g_pads.load() == 0) return true;
      const Source source = CurrentSource();
      if (source == Source::kHardware || (source == Source::kUnknown && !PadInUse())) return true;
      NoteDropped();
      return false;
    }
    default:
      return true;
  }
}

}  // namespace

void InstallPadFilter() {
  SDL_SetEventFilter(&Filter, nullptr);
}
