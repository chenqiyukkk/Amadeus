cmake_minimum_required(VERSION 3.22)
cmake_policy(SET CMP0091 NEW)
project(AmadeusOfflineDraft LANGUAGES C CXX)
set(CMAKE_MSVC_RUNTIME_LIBRARY MultiThreaded)
set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
foreach(flag BUILD_SHARED_LIBS WHISPER_BUILD_TESTS WHISPER_BUILD_EXAMPLES WHISPER_BUILD_SERVER
             WHISPER_CURL WHISPER_OPENVINO GGML_OPENMP GGML_NATIVE GGML_AVX GGML_AVX2 GGML_AVX512
             GGML_F16C GGML_FMA GGML_SSE42 GGML_BMI2 GGML_BACKEND_DL GGML_CUDA GGML_VULKAN
             GGML_BLAS GGML_LLAMAFILE GGML_CPU_REPACK GGML_CCACHE GGML_BUILD_EXAMPLES GGML_BUILD_TESTS)
  set(${flag} OFF CACHE BOOL "" FORCE)
endforeach()
if(MSVC)
  add_compile_options(/utf-8 /Brepro)
  add_link_options(/Brepro)
endif()
add_subdirectory(whisper upstream EXCLUDE_FROM_ALL)
add_executable(Recognize Recognize.cpp)
target_link_libraries(Recognize PRIVATE whisper)
