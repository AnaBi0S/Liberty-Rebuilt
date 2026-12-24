# Liberty Rebuilt - ReXGlue recompiled project
#
# The SDK package provides rexglue_project and the rexglue_setup_* functions.

cmake_minimum_required(VERSION 3.25)
project(liberty LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 23)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

if (REXSDK_DIR)
  add_subdirectory("${REXSDK_DIR}" rexglue-sdk)
else ()
  find_package(rexglue 0.15.0 REQUIRED CONFIG)
endif ()
rexglue_project(liberty OUTPUT_DIR generated/default)

# Host sources. src/main.cpp stays on the executable.
set(LIBERTY_HOST_SOURCES src/hooks.cpp src/frame_rate.cpp src/pad_filter.cpp src/test_input.cpp)

# OBJECT and never STATIC, an archive drops the REX_EXPORT symbols.
add_library(liberty_common OBJECT ${LIBERTY_HOST_SOURCES})
rexglue_setup_host_library(liberty_common)
target_link_libraries(liberty_common PRIVATE SDL3::SDL3)

if (WIN32)
  enable_language(RC)
  add_executable(liberty WIN32 src/main.cpp src/liberty.rc)
  set_source_files_properties(src/liberty.rc PROPERTIES OBJECT_DEPENDS "${CMAKE_CURRENT_SOURCE_DIR}/src/liberty.ico")
else ()
  add_executable(liberty src/main.cpp)
endif ()

rexglue_setup_target(liberty)
target_link_libraries(liberty PRIVATE liberty_common SDL3::SDL3)

# The C++ runtime of llvm-mingw, which the SDK modules and liberty.exe load.
if (WIN32)
  foreach (runtime libc++.dll libunwind.dll)
    if (EXISTS "${rexglue_DIR}/../../../bin/${runtime}")
      list(APPEND LIBERTY_RUNTIME "${rexglue_DIR}/../../../bin/${runtime}")
    endif ()
  endforeach ()
  if (LIBERTY_RUNTIME)
    add_custom_command(TARGET liberty POST_BUILD
      COMMAND ${CMAKE_COMMAND} -E copy_if_different ${LIBERTY_RUNTIME} "$<TARGET_FILE_DIR:liberty>" VERBATIM)
  endif ()
endif ()
