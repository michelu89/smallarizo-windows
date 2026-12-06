cmake_minimum_required(VERSION 3.25)
project(smznative LANGUAGES C CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

set(SMZ_DEPS "" CACHE STRING "Static libraries linked into smznative")
set(SMZ_PREFIX "" CACHE PATH "Install prefix of the dependencies")

set(SMZ_SOURCES
    src/smz_codec.c
    src/smz_avif.c
    src/smz_jxl.c
    src/smz_pdf.cpp
    src/smz_pdf_merge.cpp
)

function(smz_configure target)
    target_include_directories(${target} PRIVATE include ${SMZ_PREFIX}/include)
    target_compile_definitions(${target} PRIVATE SMZ_BUILDING JXL_STATIC_DEFINE JXL_THREADS_STATIC_DEFINE _CRT_SECURE_NO_WARNINGS
        POINTERHOLDER_TRANSITION=4)
    target_compile_options(${target} PRIVATE /W3 /utf-8 /Gy /Gw)
    set_target_properties(${target} PROPERTIES MSVC_RUNTIME_LIBRARY MultiThreaded)
endfunction()

add_library(smznative SHARED ${SMZ_SOURCES})
smz_configure(smznative)
target_compile_definitions(smznative PRIVATE SMZ_SHARED)
target_link_libraries(smznative PRIVATE ${SMZ_DEPS} ntdll userenv bcrypt advapi32 kernel32)
target_link_options(smznative PRIVATE /OPT:REF /OPT:ICF /DEBUG)

add_library(smznative_static STATIC ${SMZ_SOURCES})
smz_configure(smznative_static)
