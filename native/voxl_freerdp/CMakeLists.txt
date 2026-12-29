cmake_minimum_required(VERSION 3.16)
project(voxl_freerdp C)

set(CMAKE_C_STANDARD 11)
set(CMAKE_POSITION_INDEPENDENT_CODE ON)

if(NOT FREERDP_PREFIX)
    message(FATAL_ERROR "FREERDP_PREFIX is required")
endif()

find_library(FREERDP3_LIB NAMES freerdp3 HINTS "${FREERDP_PREFIX}/lib" "${FREERDP_PREFIX}/lib64" NO_DEFAULT_PATH REQUIRED)
find_library(WINPR3_LIB NAMES winpr3 HINTS "${FREERDP_PREFIX}/lib" "${FREERDP_PREFIX}/lib64" NO_DEFAULT_PATH REQUIRED)

add_library(voxl_freerdp SHARED voxl_freerdp.c)
target_include_directories(voxl_freerdp PRIVATE
    "${FREERDP_PREFIX}/include/freerdp3"
    "${FREERDP_PREFIX}/include/winpr3")
target_link_libraries(voxl_freerdp PRIVATE "${FREERDP3_LIB}" "${WINPR3_LIB}")

if(APPLE)
    set_target_properties(voxl_freerdp PROPERTIES
        INSTALL_RPATH "@loader_path"
        BUILD_WITH_INSTALL_RPATH TRUE)
elseif(UNIX)
    set_target_properties(voxl_freerdp PROPERTIES
        INSTALL_RPATH "$ORIGIN"
        BUILD_WITH_INSTALL_RPATH TRUE)
endif()
