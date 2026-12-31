package io.github.hlgaukll.lazycontrol.pictures

internal class GivenPictures {
    private val given = LinkedHashMap<PictureName, SmallPicture>()

    fun add(picture: SmallPicture) {
        given.remove(picture.name)
        given[picture.name] = picture
        if (given.size > MAX_PICTURES) given.remove(given.keys.first())
    }

    fun find(name: PictureName): SmallPicture? = given[name]

    private companion object {
        const val MAX_PICTURES = 64
    }
}
