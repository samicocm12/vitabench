# Builds vitabench.suprx, the plugin that tests finished programs in Vita3K.
#   cmake -S layer -B build-plugin && cmake --build build-plugin
# SPDX-License-Identifier: MIT
cmake_minimum_required(VERSION 3.16)
if(NOT DEFINED CMAKE_TOOLCHAIN_FILE)
  set(CMAKE_TOOLCHAIN_FILE "$ENV{VITASDK}/share/vita.toolchain.cmake" CACHE PATH "toolchain file")
endif()
project(vitabench C)
include("${VITASDK}/share/vita.cmake" REQUIRED)

add_executable(vitabench plugin.c core.c graphics.c kubridge.c scelibc.c)
target_compile_definitions(vitabench PRIVATE VITABENCH_PLUGIN)
target_compile_options(vitabench PRIVATE -O2 -Wall -fno-builtin -fno-tree-loop-distribute-patterns)
target_link_options(vitabench PRIVATE -nostdlib)
target_link_libraries(vitabench taihen_stub kubridge_stub SceVshBridge_stub SceGxm_stub SceDisplay_stub
  SceIofilemgr_stub SceSysmem_stub SceLibKernel_stub SceKernelThreadMgr_stub SceProcessmgr_stub SceKernelModulemgr_stub gcc)
configure_file(exports.yml exports.yml COPYONLY) # beside the build, whose path must not contain a space
vita_create_self(vitabench.suprx vitabench CONFIG ${CMAKE_CURRENT_BINARY_DIR}/exports.yml UNSAFE)
