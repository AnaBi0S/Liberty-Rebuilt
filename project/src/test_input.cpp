// Developer aid: LIBERTY_TEST_INPUT plays a list of controller presses, so that a test run needs neither a player nor the
// keyboard focus. Without the variable, this file changes nothing.
//
//   LIBERTY_TEST_INPUT=20:A;95.5:RT:6;96:LEFT_STICK_LEFT:0.5      second:control[:seconds held], 0.15 when left out
//
// LIBERTY_LOG_INPUT=<file> writes every change of the controller state that the game receives to that file.

#include <rex/ppc/hook.h>

#include <chrono>
#include <cstdio>
#include <cstdlib>
#include <sstream>
#include <string>
#include <vector>

#include "generated/addresses.h"
#include "generated/default/liberty_pch.h"

#if defined(LIBERTY_FN_InputGetState)

namespace {

struct Press {
  double from, to;
  std::string control;
};

std::vector<Press> ReadScript() {
  std::vector<Press> script;
  const char* text = std::getenv("LIBERTY_TEST_INPUT");
  if (!text) return script;
  std::istringstream items(text);
  for (std::string item; std::getline(items, item, ';');) {
    std::istringstream parts(item);
    std::string at, control, held;
    std::getline(parts, at, ':');
    std::getline(parts, control, ':');
    std::getline(parts, held, ':');
    const double from = std::strtod(at.c_str(), nullptr);
    script.push_back({from, from + (held.empty() ? 0.15 : std::strtod(held.c_str(), nullptr)), control});
  }
  return script;
}

struct Button {
  const char* name;
  u16 bit;
};
constexpr Button kButtons[] = {
    {"UP", 0x0001},    {"DOWN", 0x0002}, {"LEFT", 0x0004}, {"RIGHT", 0x0008}, {"START", 0x0010},
    {"BACK", 0x0020},  {"LS", 0x0040},   {"RS", 0x0080},   {"LB", 0x0100},    {"RB", 0x0200},
    {"A", 0x1000},     {"B", 0x2000},    {"X", 0x4000},    {"Y", 0x8000},
};

// Stick and trigger noise is left out: only the buttons and large movements start a new line.
void LogState(u32 user, u32 result, u16 buttons, u8 lt, u8 rt, const i16 (&axis)[4]) {
  static std::FILE* file = [] {
    const char* path = std::getenv("LIBERTY_LOG_INPUT");
    return path ? std::fopen(path, "w") : nullptr;
  }();
  if (!file || user >= 4) return;
  static const auto start = std::chrono::steady_clock::now();
  static std::string last[4];
  char line[160];
  std::snprintf(line, sizeof(line), "user %u result %u buttons %04X triggers %d %d sticks %d %d %d %d", user, result, buttons,
                lt / 64, rt / 64, axis[0] / 8192, axis[1] / 8192, axis[2] / 8192, axis[3] / 8192);
  if (last[user] == line) return;
  last[user] = line;
  const double now = std::chrono::duration<double>(std::chrono::steady_clock::now() - start).count();
  std::fprintf(file, "%9.3f %s\n", now, line);
  std::fflush(file);
}

}  // namespace

// XInputGetState(user, state). The state holds a packet number, the buttons, two triggers and four stick axes.
REX_EXTERN(LIBERTY_ORIGINAL_InputGetState);
REX_HOOK_RAW(LIBERTY_FN_InputGetState) {
  static const std::vector<Press> script = ReadScript();
  const u32 user = ctx.r3.u32;
  const u32 state = ctx.r4.u32;
  LIBERTY_ORIGINAL_InputGetState(ctx, base);
  if (state != 0) {
    i16 read[4];
    for (u32 i = 0; i < 4; ++i) read[i] = static_cast<i16>(REX_LOAD_U16(state + 8 + 2 * i));
    LogState(user, ctx.r3.u32, REX_LOAD_U16(state + 4), REX_LOAD_U8(state + 6), REX_LOAD_U8(state + 7), read);
  }
  if (script.empty() || user != 0 || state == 0) return;

  static const auto start = std::chrono::steady_clock::now();
  static u32 packet = 0;
  const double now = std::chrono::duration<double>(std::chrono::steady_clock::now() - start).count();
  u16 buttons = 0;
  u8 left_trigger = 0, right_trigger = 0;
  i16 axis[4] = {};
  for (const Press& press : script) {
    if (now < press.from || now >= press.to) continue;
    for (const Button& button : kButtons) {
      if (press.control == button.name) buttons |= button.bit;
    }
    if (press.control == "LT") left_trigger = 255;
    if (press.control == "RT") right_trigger = 255;
    if (press.control == "LEFT_STICK_LEFT") axis[0] = -32767;
    if (press.control == "LEFT_STICK_RIGHT") axis[0] = 32767;
    if (press.control == "LEFT_STICK_UP") axis[1] = 32767;
    if (press.control == "LEFT_STICK_DOWN") axis[1] = -32767;
    if (press.control == "RIGHT_STICK_LEFT") axis[2] = -32767;
    if (press.control == "RIGHT_STICK_RIGHT") axis[2] = 32767;
    if (press.control == "RIGHT_STICK_UP") axis[3] = 32767;
    if (press.control == "RIGHT_STICK_DOWN") axis[3] = -32767;
  }
  REX_STORE_U32(state + 0, ++packet);
  REX_STORE_U16(state + 4, buttons);
  REX_STORE_U8(state + 6, left_trigger);
  REX_STORE_U8(state + 7, right_trigger);
  for (u32 i = 0; i < 4; ++i) REX_STORE_U16(state + 8 + 2 * i, static_cast<u16>(axis[i]));
  ctx.r3.u64 = 0;
}

#endif  // LIBERTY_FN_InputGetState
