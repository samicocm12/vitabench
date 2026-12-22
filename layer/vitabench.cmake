# Vitabench: adds the test layer to a VitaSDK program. SPDX-License-Identifier: MIT
#
#   option(VITABENCH "Build for the PC test bench" OFF)
#   if(VITABENCH)
#     include(path/to/vitabench/layer/vitabench.cmake)
#     vitabench_enable(my_program)       # after target_link_libraries(my_program ...)
#   endif()
#
# Or without touching the port at all (CMake 3.19 or later):
#
#   cmake -S port -B build-bench -DCMAKE_PROJECT_INCLUDE=/path/to/vitabench/layer/vitabench.cmake -DVITABENCH_TARGET=my_program
#
# No source file changes. KUBRIDGE and SCELIBC force the parts for "so-loader"
# ports; they are found by themselves when the program links these libraries.
set(VITABENCH_LAYER "${CMAKE_CURRENT_LIST_DIR}")

function(vitabench_enable target)
  cmake_parse_arguments(VB "KUBRIDGE;SCELIBC" "" "" ${ARGN})
  get_target_property(libs ${target} LINK_LIBRARIES)
  if(libs MATCHES "kubridge")
    set(VB_KUBRIDGE ON)
  endif()
  if(libs MATCHES "SceLibcBridge")
    set(VB_SCELIBC ON)
  endif()

  set(wraps main malloc calloc realloc memalign
    sceKernelAllocMemBlock sceKernelFreeMemBlock sceKernelExitProcess
    sceKernelCreateThread sceKernelExitDeleteThread sceKernelDeleteThread
    sceIoOpen sceIoRead sceIoPread sceIoWrite sceIoPwrite
    sceClibMspaceCreate sceClibMspaceMalloc sceClibMspaceCalloc sceClibMspaceMemalign
    sceClibMspaceRealloc sceClibMspaceFree sceClibMspaceMallocStats
    sceGxmDraw sceGxmDrawInstanced sceGxmDrawPrecomputed sceGxmBeginScene
    sceGxmSetVertexProgram sceGxmSetFragmentProgram sceGxmSetFragmentTexture sceGxmSetVertexTexture
    sceGxmSetVertexStream sceGxmSetVertexUniformBuffer sceGxmSetFragmentUniformBuffer
    sceGxmReserveVertexDefaultUniformBuffer sceGxmReserveFragmentDefaultUniformBuffer
    sceDisplaySetFrameBuf)
  set(files core.c graphics.c link.c)
  set(stubs SceGxm_stub SceDisplay_stub)
  if(VB_KUBRIDGE)
    list(APPEND wraps kuKernelAllocMemBlock kuKernelFlushCaches kuKernelMemProtect
      kuKernelCpuUnrestrictedMemcpy _vshKernelSearchModuleByName)
    list(APPEND files kubridge.c)
    list(APPEND stubs kubridge_stub SceVshBridge_stub)
  endif()
  if(VB_SCELIBC)
    list(APPEND files scelibc.c)
  endif()

  list(TRANSFORM files PREPEND "${VITABENCH_LAYER}/")
  list(TRANSFORM wraps PREPEND "-Wl,--wrap=")
  target_sources(${target} PRIVATE ${files})
  target_link_options(${target} PRIVATE ${wraps})
  set_property(TARGET ${target} APPEND PROPERTY LINK_LIBRARIES ${stubs}) # whatever form the port uses
  message(STATUS "Vitabench layer added to ${target}: PC test build, not for the console")
endfunction()

if(VITABENCH_TARGET AND CMAKE_CURRENT_SOURCE_DIR STREQUAL CMAKE_SOURCE_DIR)
  cmake_language(DEFER CALL vitabench_enable ${VITABENCH_TARGET})
endif()