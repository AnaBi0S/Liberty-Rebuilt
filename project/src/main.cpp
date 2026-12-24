// Liberty Rebuilt - ReXGlue recompiled project.

#include <rex/app/title_app.h>
#include <rex/setting.h>
#include <rex/settings_registry.h>

#include <array>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <initializer_list>
#include <string>
#include <utility>

#include "generated/default/liberty_init.h"
#include "pad_filter.h"

#if defined(_WIN32)
#include <windows.h>
#endif

namespace {

// <install>\game\liberty.exe runs the files of <install>\game_files.
std::string DefaultGameRoot() {
#if defined(_WIN32)
  wchar_t buffer[32768];
  const DWORD length = GetModuleFileNameW(nullptr, buffer, static_cast<DWORD>(std::size(buffer)));
  if (length == 0 || length >= std::size(buffer)) return {};
  std::error_code error;
  const auto folder = std::filesystem::path(buffer).parent_path().parent_path() / L"game_files";
  if (!std::filesystem::exists(folder / L"default.xex", error)) return {};
  const std::u8string text = folder.u8string();
  return std::string(text.begin(), text.end());
#else
  return {};
#endif
}

}  // namespace

class LibertyApp : public rex::app::TitleApp {
 public:
  LibertyApp() : TitleApp("liberty", GetRecompiledModule()) {}

 protected:
  // The defaults of this game. The config file, the environment and the command line override them.
  rex::Result<void> OnConfigure(rex::SettingsRegistry& settings) override {
    const std::initializer_list<std::pair<const char*, std::string>> defaults = {
        {"ui.title", "Liberty Rebuilt"},
        {"app.single_instance", "liberty-rebuilt"},
        {"title.game_root", DefaultGameRoot()},
        {"ui.cursor_timeout", "2"},
        {"log.folder_sessions", "10"},
    };
    for (const auto& [name, value] : defaults) {
      if (!value.empty()) (void)settings.SetText(rex::SettingLayer::kTitle, name, value);
    }
    InstallPadFilter();
    return rex::Ok();
  }

  // Developer aid: LIBERTY_DUMP_IMAGE=<file> writes the unpacked executable image and ends. tools\find_functions.py
  // reads it to find the functions that the game reaches only through pointers.
  rex::Result<void> OnTitleLaunch(rex::kernel::TitleRuntime& title) override {
    REX_TRY_VOID(TitleApp::OnTitleLaunch(title));
    const char* target = std::getenv("LIBERTY_DUMP_IMAGE");
    if (!target || !*target) return rex::Ok();
    std::ofstream out(target, std::ios::binary);
    std::array<std::byte, 0x1000> page;
    for (rex::u32 at = REX_IMAGE_BASE; at < REX_IMAGE_BASE + REX_IMAGE_SIZE; at += 0x1000) {
      page.fill(std::byte{0});
      (void)REX_GUEST_MEMORY()->CopyFrom(at, page);
      out.write(reinterpret_cast<const char*>(page.data()), page.size());
    }
    out.close();
    std::_Exit(out ? 0 : 1);
  }
};

REX_TITLE_APP(LibertyApp)
