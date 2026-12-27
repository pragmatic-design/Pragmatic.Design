import java.awt.image.Raster;
import java.io.File;
import java.io.FileOutputStream;
import java.nio.charset.StandardCharsets;
import javax.imageio.ImageIO;
import javax.imageio.stream.ImageInputStream;
import org.apache.pdfbox.jbig2.JBIG2ImageReader;
import org.apache.pdfbox.jbig2.JBIG2ImageReaderSpi;

/**
 * Decodes a JBIG2 file, or a stream of segments as PDF embeds one, with Apache PDFBox's jbig2-imageio, and writes its
 * first page as a binary PBM: java -cp jbig2-imageio.jar Decode.java in.jb2 out.pbm. Run by make-references.py.
 */
public final class Decode {
    public static void main(String[] args) throws Exception {
        try (ImageInputStream input = ImageIO.createImageInputStream(new File(args[0]))) {
            JBIG2ImageReader reader = new JBIG2ImageReader(new JBIG2ImageReaderSpi());
            reader.setInput(input);
            Raster raster = reader.readRaster(0, reader.getDefaultReadParam());
            int width = raster.getWidth();
            int height = raster.getHeight();
            int stride = (width + 7) / 8;
            byte[] rows = new byte[stride * height];
            for (int y = 0; y < height; y++) {
                for (int x = 0; x < width; x++) {
                    // The reader's raster has 0 for black, as an image of PDF's DeviceGray has it.
                    if (raster.getSample(x, y, 0) == 0) {
                        rows[y * stride + x / 8] |= (byte) (0x80 >> (x % 8));
                    }
                }
            }
            try (FileOutputStream output = new FileOutputStream(args[1])) {
                output.write(("P4\n" + width + " " + height + "\n").getBytes(StandardCharsets.US_ASCII));
                output.write(rows);
            }
        }
    }
}
