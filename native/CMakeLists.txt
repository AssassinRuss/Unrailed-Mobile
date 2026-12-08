cmake_minimum_required(VERSION 3.22)
project(unrailed_native C CXX)

set(CMAKE_C_STANDARD 11)
set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

set(SDL2_INCLUDE_DIR "" CACHE PATH "SDL2 include directory")
set(SDL2_LIBRARY "" CACHE FILEPATH "Path to libSDL2.so")
set(FREETYPE_INCLUDE_DIR "" CACHE PATH "FreeType include directory")

add_library(theorafile SHARED src/theorafile_stub.c)
set_target_properties(theorafile PROPERTIES OUTPUT_NAME "theorafile")

add_library(fmod SHARED src/fmod_stub.c)
set_target_properties(fmod PROPERTIES OUTPUT_NAME "fmod")

add_library(fmodstudio SHARED src/fmodstudio_stub.c)
set_target_properties(fmodstudio PROPERTIES OUTPUT_NAME "fmodstudio")

add_library(PhotonBridge SHARED src/photon_bridge.cpp)
set_target_properties(PhotonBridge PROPERTIES OUTPUT_NAME "PhotonBridge")
target_link_libraries(PhotonBridge PRIVATE log)

add_library(unrailed_main SHARED src/unrailed_main.cpp)
set_target_properties(unrailed_main PROPERTIES OUTPUT_NAME "unrailed_main")
target_include_directories(unrailed_main PRIVATE "${SDL2_INCLUDE_DIR}")
target_link_libraries(unrailed_main PRIVATE "${SDL2_LIBRARY}" PhotonBridge log)

add_library(ft_abi_check STATIC src/ft_abi_check.c)
target_include_directories(ft_abi_check PRIVATE "${FREETYPE_INCLUDE_DIR}")
