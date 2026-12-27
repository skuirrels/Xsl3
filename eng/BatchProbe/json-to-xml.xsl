<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
 <xsl:param name="s"/><xsl:output method="xml" indent="no" omit-xml-declaration="yes"/>
 <xsl:template match="/"><xsl:sequence select="json-to-xml($s)"/></xsl:template>
</xsl:stylesheet>
