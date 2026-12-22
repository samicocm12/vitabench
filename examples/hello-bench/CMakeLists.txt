cmake_minimum_required(VERSION 3.16)
if(NOT DEFINED CMAKE_TOOLCHAIN_FILE)
  set(CMAKE_TOOLCHAIN_FILE "$ENV{VITASDK}/share/vita.toolchain.cmake" CACHE PATH "toolchain file")
endif()
project(hello_bench C)
include("${VITASDK}/share/vita.cmake" REQUIRED)

option(VITABENCH "Build for the PC test bench" OFF)

add_executable(hello_bench main.c)
target_link_libraries(hello_bench SceDisplay_stub)

if(VITABENCH)
  include("${CMAKE_CURRENT_LIST_DIR}/../../layer/vitabench.cmake")
  vitabench_enable(hello_bench)
endif()

vita_create_self(eboot.bin hello_bench)
vita_create_vpk(hello_bench.vpk VBCH00001 eboot.bin VERSION "01.00" NAME "Hello bench")
